var builder = DistributedApplication.CreateBuilder(args);

var mongoDb = builder.AddMongoDB("mongodb", port: 57017)
    .WithDataVolume();

var rabbitMq = builder.AddRabbitMQ("rabbitmq", port: 55672)
    .WithDataVolume()
    .WithManagementPlugin(port: 45672);

// Optional: unset => both APIs start read-only (login 503, admin tokens rejected). Set it locally with
// aspire secret set Parameters:admin-password <pw>
var adminPassword = builder.AddParameter("admin-password", secret: true)
    .AsOptional();

// Generated on the first run and kept in Aspire's secret store for this AppHost, so tokens survive restarts.
var adminJwtSigningKey = builder.AddParameter("admin-jwt-signing-key",
    new GenerateParameterDefault { MinLength = 32, Special = false }, secret: true, persist: true);

var dbMigration = builder.AddDotnetProject("productdetails-dbmigration", "../ProductDetails.DbMigration/ProductDetails.DbMigration.csproj")
    .WithReferenceWait(mongoDb);

var api = builder.AddDotnetProject("productdetails-api", "../ProductDetails.Api/ProductDetails.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq)
    .WithEnvironment("ADMIN_PASSWORD", adminPassword)
    .WithEnvironment("ADMIN_JWT_SIGNING_KEY", adminJwtSigningKey);

builder.AddDotnetProject("productdetails-tagging-worker", "../ProductDetails.Tagging.Worker/ProductDetails.Tagging.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq);

var promotionApi = builder.AddDotnetProject("productdetails-promotion-api", "../ProductDetails.Promotion.Api/ProductDetails.Promotion.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq)
    .WithEnvironment("ADMIN_PASSWORD", adminPassword)
    .WithEnvironment("ADMIN_JWT_SIGNING_KEY", adminJwtSigningKey);

builder.AddDotnetProject("productdetails-promotion-worker", "../ProductDetails.Promotion.Worker/ProductDetails.Promotion.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq);

builder.AddDotnetProject("productdetails-worker", "../ProductDetails.Worker/ProductDetails.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WaitForCompletion(dbMigration)
    .WithReferenceWait(rabbitMq);

builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithReference(promotionApi)
    .WaitFor(promotionApi)
    .WithEnvironment("VITE_API_URL", api.GetEndpoint("http"))
    .WithEnvironment("VITE_PROMOTION_API_URL", promotionApi.GetEndpoint("http"));

builder.Build().Run();
