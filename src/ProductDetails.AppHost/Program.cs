var builder = DistributedApplication.CreateBuilder(args);

var mongoDb = builder.AddMongoDB("mongodb", port: 57017)
    .WithDataVolume();

var rabbitMq = builder.AddRabbitMQ("rabbitmq", port: 55672)
    .WithDataVolume()
    .WithManagementPlugin(port: 45672);

builder.AddDotnetProject("productdetails-dbmigration", "../ProductDetails.DbMigration/ProductDetails.DbMigration.csproj")
    .WithReferenceWait(mongoDb);

var api = builder.AddDotnetProject("productdetails-api", "../ProductDetails.Api/ProductDetails.Api.csproj")
    .WithExternalHttpEndpoints()
    .WithReferenceWait(mongoDb);

builder.AddDotnetProject("productdetails-tagging-worker", "../ProductDetails.Tagging.Worker/ProductDetails.Tagging.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WithReferenceWait(rabbitMq);

builder.AddDotnetProject("productdetails-promotion-api", "../ProductDetails.Promotion.Api/ProductDetails.Promotion.Api.csproj")
    .WithReferenceWait(mongoDb)
    .WithReferenceWait(rabbitMq);

builder.AddDotnetProject("productdetails-promotion-worker", "../ProductDetails.Promotion.Worker/ProductDetails.Promotion.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WithReferenceWait(rabbitMq);

builder.AddDotnetProject("productdetails-worker", "../ProductDetails.Worker/ProductDetails.Worker.csproj")
    .WithReferenceWait(mongoDb)
    .WithReferenceWait(rabbitMq);

builder.AddViteApp("productdetails-web", "../productdetails-web")
    .WithReference(api)
    .WaitFor(api)
    .WithEnvironment("VITE_GRAPHQL_URL", ReferenceExpression.Create($"{api.GetEndpoint("http")}/graphql"));

builder.Build().Run();
