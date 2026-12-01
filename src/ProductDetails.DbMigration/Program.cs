using MongoDB.Driver;
using ProductDetails.DbMigration;

var builder = Host.CreateApplicationBuilder(args);

builder.AddServiceDefaults();

var db = await DB.InitAsync("ProductDetails",
    MongoClientSettings.FromConnectionString(builder.Configuration.GetConnectionString("MongoDb")));

builder.Services.AddSingleton(db);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
