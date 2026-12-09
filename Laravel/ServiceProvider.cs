namespace Laravel;

public abstract class ServiceProvider
{
    public virtual void Register(ApplicationBuilder builder) { }

    public virtual void Boot(Application app) { }
}
