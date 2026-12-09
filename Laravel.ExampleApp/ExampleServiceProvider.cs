namespace Laravel.ExampleApp;

public sealed class ExampleServiceProvider : ServiceProvider
{
    public override void Register(ApplicationBuilder builder)
    {
        builder.NativeBuilder.Services.AddSingleton<ExampleGreeting>();
    }
}

public sealed class ExampleGreeting
{
    public string Message => "Hello from Laravel for C#!";
}
