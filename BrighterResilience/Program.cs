using BrighterResilience;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Paramore.Brighter;
using Paramore.Brighter.Extensions;
using Paramore.Brighter.Extensions.DependencyInjection;
using Paramore.Brighter.Logging.Attributes;
using Paramore.Brighter.Observability;
using Paramore.Brighter.Policies.Attributes;
using Paramore.Brighter.ServiceActivator.Extensions.DependencyInjection;
using Paramore.Brighter.ServiceActivator.Extensions.Hosting;
using Polly;
using Polly.CircuitBreaker;
using Polly.Registry;
using Polly.Retry;

var routingKey = new RoutingKey("greeting.command");

var bus = new InternalBus();

var publications = new Publication[] {
    new Publication<GreetingCommand> { Topic = routingKey},
};

var subscriptions = new Subscription[]
{
    new Subscription<GreetingCommand>(routingKey: routingKey),
};

var resiliencePipelineRegistry = new ResiliencePipelineRegistry<string>();

resiliencePipelineRegistry.TryAddBuilder<GreetingCommand>("MyGenericTimeoutPipeline",
    (builder, context) => builder.AddTimeout(TimeSpan.FromSeconds(5)));

resiliencePipelineRegistry.TryAddBuilder("MyNonGenericTimeoutPipeline",
    (builder, context) => builder.AddTimeout(TimeSpan.FromSeconds(5)));

resiliencePipelineRegistry.TryAddBuilder<GreetingCommand>("MyGenericRetryPipeline",
    (builder, context) => builder.AddRetry(new RetryStrategyOptions<GreetingCommand>
    {
        MaxRetryAttempts = 3,
        Delay = TimeSpan.FromMilliseconds(50),
        BackoffType = DelayBackoffType.Linear
    }));

resiliencePipelineRegistry.TryAddBuilder<GreetingCommand>("MyGenericCircuitBreakerPipeline",
    (builder, context) => builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions<GreetingCommand>
    {
        FailureRatio = 0.5,
        MinimumThroughput = 10,
        BreakDuration = TimeSpan.FromSeconds(30)
    }));

var host = Host.CreateDefaultBuilder()
    .ConfigureServices((context, services) =>
    {
        services.AddConsumers(options =>
        {
            options.Subscriptions = subscriptions;
            options.ResiliencePipelineRegistry = resiliencePipelineRegistry.AddBrighterDefault();
            options.DefaultChannelFactory = new InMemoryChannelFactory(bus, TimeProvider.System);
        })
        .AddProducers((config) =>
        {
            config.ProducerRegistry = new InMemoryProducerRegistryFactory(bus, publications, InstrumentationOptions.All).Create(); 
        })
        .AutoFromAssemblies();
        
        services.AddHostedService<ServiceActivatorHostedService>();
    })
    .UseConsoleLifetime()
    .Build();

var commandProcessor = host.Services.GetService<IAmACommandProcessor>();

commandProcessor?.Post(new GreetingCommand("Ian"));

await host.RunAsync();

