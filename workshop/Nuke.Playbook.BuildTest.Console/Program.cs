using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nuke.Playbook.BuildTest.Console;

var builder = Host.CreateDefaultBuilder(args)
    // add a hosted service
    .ConfigureServices(services => services.AddHostedService<Worker>());

// run the application
await builder.Build().RunAsync().ConfigureAwait(false);


namespace Nuke.Playbook.BuildTest.Console
{
    [UsedImplicitly]
    [SuppressMessage("Performance", "CA1812", Justification = "Instance created by DI")]
    internal sealed class Worker : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            System.Console.WriteLine($"Hello, World! From net8.0");
            System.Console.WriteLine("Waiting forever");
            await Task.Delay(-1, stoppingToken).ConfigureAwait(false);
        }
    }
}
