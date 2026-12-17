using Laravel.ExampleApp;

var builder = ExampleApplication.Configure(args);

var app = await builder.BuildAsync();

await app.RunAsync();
