<#
.SYNOPSIS
    Resets the ProductDetails database and seeds the music-gear catalog.

.DESCRIPTION
    Run this while the Aspire AppHost is running (`aspire start`). The script:

      1. Deletes all documents from Products, Promotions and ProductTags (keeps migrations and indexes).
      2. Creates temporary Admin JWTs with `dotnet user-jwts` (removed again at the end).
      3. Inserts the products through the Products API at their full price.
      4. Creates promotions through the Promotion API. The promotion and tagging workers then set the
         sale price, wasPrice and the Save / FlashDeal tags.
      5. Adds the BestSeller tags directly in MongoDB (no API or worker creates them).
      6. Waits until every promotion has been applied.

    Flash deals are promotions ending in under 2 days, so they expire ~47 hours after seeding.
    Re-run the script to restore them.

.EXAMPLE
    ./scripts/Seed-MusicGear.ps1

.EXAMPLE
    ./scripts/Seed-MusicGear.ps1 -ApiUrl http://localhost:5076 -PromotionApiUrl http://localhost:5110
#>
[CmdletBinding()]
param(
    [string]$ApiUrl = 'http://localhost:5076',
    [string]$PromotionApiUrl = 'http://localhost:5110',
    [int]$TimeoutSeconds = 90
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$apiProject = Join-Path $repoRoot 'src/ProductDetails.Api'
$promotionProject = Join-Path $repoRoot 'src/ProductDetails.Promotion.Api'

# Image is the file prefix in src/productdetails-web/public/images/products (<image>-sm.png / <image>-lg.png).
$products = @(
    @{ Stockcode = 'MG-001'; Name = 'Instrument Cable 3m';     Image = 'cable';        Price = 20.50; Description = 'Shielded 3m instrument cable with straight 1/4 inch jacks and a red braided jacket.' }
    @{ Stockcode = 'MG-002'; Name = 'Electric Guitar Strings'; Image = 'bendys';       Price = 12.00; Description = 'Nickel-wound electric guitar strings, regular light gauge 10-46.' }
    @{ Stockcode = 'MG-003'; Name = 'Guitar Picks Various';    Image = 'picks';        Price = 6.00;  Description = 'Assorted pack of guitar picks in mixed shapes, colors and thicknesses.' }
    @{ Stockcode = 'MG-004'; Name = 'Crash Cymbal 20 inch';    Image = 'cymbal';       Price = 99.00; Description = '20 inch bronze crash cymbal with a bright, fast-decaying shimmer.' }
    @{ Stockcode = 'MG-005'; Name = 'Distortion Pedal';        Image = 'distortion';   Price = 89.00; Description = 'Overdrive and distortion pedal with gain, tone and level controls and true bypass.' }
    @{ Stockcode = 'MG-006'; Name = 'Ukulele';                 Image = 'ukulele';      Price = 46.00; Description = 'Soprano ukulele with a mahogany body, nylon strings and geared tuners.' }
    @{ Stockcode = 'MG-007'; Name = 'Gig Bag';                 Image = 'gigbag';       Price = 39.00; Description = 'Padded electric guitar gig bag with backpack straps and a front accessory pocket.' }
    @{ Stockcode = 'MG-008'; Name = 'Drumsticks';              Image = 'drumsticks';   Price = 14.00; Description = 'Pair of 5A hickory drumsticks with wood tips.' }
    @{ Stockcode = 'MG-009'; Name = 'Guitar Cable 3m';         Image = 'guitar-cable'; Price = 9.00;  Description = '3m guitar cable with gold-plated 1/4 inch jacks.' }
    @{ Stockcode = 'MG-010'; Name = 'Dynamic Microphone';      Image = 'microphone';   Price = 95.00; Description = 'Cardioid dynamic broadcast microphone with a desk stand, for vocals and streaming.' }
    @{ Stockcode = 'MG-011'; Name = 'Guitar T-Shirt';          Image = 't-shirt';      Price = 29.00; Description = 'Blue cotton T-shirt with an electric guitar print.' }
    @{ Stockcode = 'MG-012'; Name = 'Dynamic Microphone';      Image = 'microphone2';  Price = 55.00; Description = 'Handheld cardioid dynamic vocal microphone for stage and rehearsal.' }
)

# The tagging worker adds FlashDeal when (EndDate - now).Days <= 1, i.e. under 2 days.
$promotions = @(
    @{ Stockcode = 'MG-001'; PromotionalPrice = 18.90; Hours = 47 }   # Flash Deal
    @{ Stockcode = 'MG-004'; PromotionalPrice = 80.00; Hours = 720 }
    @{ Stockcode = 'MG-005'; PromotionalPrice = 79.90; Hours = 720 }
    @{ Stockcode = 'MG-008'; PromotionalPrice = 11.00; Hours = 47 }   # Flash Deal
    @{ Stockcode = 'MG-010'; PromotionalPrice = 86.00; Hours = 720 }
    @{ Stockcode = 'MG-011'; PromotionalPrice = 24.00; Hours = 47 }   # Flash Deal
)

$bestSellers = @('MG-006')

function Invoke-Mongo([string]$Script) {
    $container = docker ps --filter 'name=^mongodb-' --format '{{.Names}}' | Select-Object -First 1
    if (-not $container) { throw 'MongoDB container not found. Is the Aspire AppHost running?' }

    $mongosh = 'mongosh --quiet -u "$MONGO_INITDB_ROOT_USERNAME" -p "$MONGO_INITDB_ROOT_PASSWORD" ' +
               '--authenticationDatabase admin --tls --tlsAllowInvalidCertificates --tlsAllowInvalidHostnames ' +
               '--eval "$SEED_JS"'
    docker exec -e "SEED_JS=$Script" $container sh -c $mongosh
    if ($LASTEXITCODE -ne 0) { throw "mongosh failed with exit code $LASTEXITCODE" }
}

function New-AdminJwt([string]$Project, [string]$Audience) {
    $json = dotnet user-jwts create --project $Project --name seed-script --role Admin --claim AdminId=seed --audience $Audience -o json
    if ($LASTEXITCODE -ne 0) { throw "dotnet user-jwts failed for $Project" }
    $jwt = ($json -join "`n") | ConvertFrom-Json
    [pscustomobject]@{ Project = $Project; Id = $jwt.Id; Token = $jwt.Token }
}

function Invoke-AdminPost([string]$Url, [string]$Token, [hashtable]$Body) {
    Invoke-RestMethod -Method Post -Uri $Url -ContentType 'application/json' `
        -Headers @{ Authorization = "Bearer $Token" } -Body ($Body | ConvertTo-Json -Compress) | Out-Null
}

# `dotnet user-jwts create/remove` rewrite appsettings.Development.json (remove even drops the Bearer scheme),
# so snapshot the files and put them back byte-for-byte when done.
$appSettings = @{}
foreach ($project in $apiProject, $promotionProject) {
    $path = Join-Path $project 'appsettings.Development.json'
    $appSettings[$path] = [IO.File]::ReadAllBytes($path)
}

$jwts = @()
try {
    Write-Host 'Resetting collections...' -ForegroundColor Cyan
    Invoke-Mongo @'
const d = db.getSiblingDB("ProductDetails");
["Products", "Promotions", "ProductTags"].forEach(c => print(`  ${c}: deleted ${d.getCollection(c).deleteMany({}).deletedCount}`));
'@

    Write-Host 'Creating temporary Admin tokens...' -ForegroundColor Cyan
    $jwts += New-AdminJwt $apiProject 'productdetails-api'
    $jwts += New-AdminJwt $promotionProject 'productdetails-promotion-api'

    Write-Host 'Inserting products...' -ForegroundColor Cyan
    foreach ($p in $products) {
        Invoke-AdminPost "$ApiUrl/products/insert" $jwts[0].Token $p
        Write-Host ("  {0}  {1}  `${2:N2}" -f $p.Stockcode, $p.Name, $p.Price)
    }

    Write-Host 'Creating promotions...' -ForegroundColor Cyan
    $now = [DateTimeOffset]::UtcNow
    foreach ($promo in $promotions) {
        Invoke-AdminPost "$PromotionApiUrl/promotions" $jwts[1].Token @{
            stockcode        = $promo.Stockcode
            promotionalPrice = $promo.PromotionalPrice
            startDateUtc     = $now.AddMinutes(-1).ToString('o')
            endDateUtc       = $now.AddHours($promo.Hours).ToString('o')
        }
        Write-Host ("  {0}  `${1:N2} for {2}h" -f $promo.Stockcode, $promo.PromotionalPrice, $promo.Hours)
    }

    Write-Host 'Adding BestSeller tags...' -ForegroundColor Cyan
    $docs = ($bestSellers | ForEach-Object {
        "{ Stockcode: `"$_`", Tags: [{ Kind: `"Information`", Category: `"BestSeller`", PromotionId: `"`", IsEnabled: true, Value: null }] }"
    }) -join ', '
    Invoke-Mongo "db.getSiblingDB(`"ProductDetails`").getCollection(`"ProductTags`").insertMany([$docs]); print(`"  $($bestSellers -join ', ')`");"

    Write-Host "Waiting for the workers to apply $($promotions.Count) promotions..." -ForegroundColor Cyan
    $query = @{ query = '{ products { stockcode name price wasPrice tags { text } } }' } | ConvertTo-Json
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    do {
        Start-Sleep -Seconds 2
        $result = Invoke-RestMethod -Method Post -Uri "$ApiUrl/graphql/" -ContentType 'application/json' -Body $query
        $applied = @($result.data.products | Where-Object { $null -ne $_.wasPrice }).Count
    } while ($applied -lt $promotions.Count -and (Get-Date) -lt $deadline)

    $result.data.products |
        Select-Object stockcode, name, price, wasPrice, @{ Name = 'tags'; Expression = { ($_.tags.text) -join ', ' } } |
        Format-Table -AutoSize | Out-Host

    if ($applied -lt $promotions.Count) {
        throw "Only $applied of $($promotions.Count) promotions were applied within $TimeoutSeconds s. Check the promotion and tagging workers."
    }
    Write-Host 'Done.' -ForegroundColor Green
}
finally {
    foreach ($jwt in $jwts) {
        dotnet user-jwts remove $jwt.Id --project $jwt.Project | Out-Null
    }
    foreach ($path in $appSettings.Keys) {
        [IO.File]::WriteAllBytes($path, $appSettings[$path])
    }
}
