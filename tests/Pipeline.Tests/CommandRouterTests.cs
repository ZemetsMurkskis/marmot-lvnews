using Pipeline.Cli;
using Pipeline.Clustering;
using Pipeline.Ingest;
using Pipeline.Render;
using Pipeline.Review;
using Pipeline.Summarize;
using Serilog;

namespace Pipeline.Tests;

public class CommandRouterTests
{
    private static ILogger SilentLogger() => new LoggerConfiguration().CreateLogger();

    private static CommandRouter RealRouter() => new(new IPipelineCommand[]
    {
        new IngestCommand(),
        new ClusterCommand(),
        new SummarizeCommand(),
        new RenderCommand(),
        new ReviewCommand(),
        new PublishCommand(),
    });

    [Fact]
    public async Task No_args_returns_usage()
    {
        var code = await RealRouter().RunAsync(Array.Empty<string>(), SilentLogger());
        Assert.Equal(ExitCodes.Usage, code);
    }

    [Fact]
    public async Task Unknown_command_returns_usage()
    {
        var code = await RealRouter().RunAsync(new[] { "frobnicate" }, SilentLogger());
        Assert.Equal(ExitCodes.Usage, code);
    }

    [Theory]
    [InlineData("help")]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task Help_returns_success(string arg)
    {
        var code = await RealRouter().RunAsync(new[] { arg }, SilentLogger());
        Assert.Equal(ExitCodes.Success, code);
    }

    [Fact]
    public async Task Ingest_dry_run_is_a_noop_success()
    {
        var code = await RealRouter().RunAsync(new[] { "ingest", "--dry-run" }, SilentLogger());
        Assert.Equal(ExitCodes.Success, code);
    }

    [Fact]
    public async Task Command_name_is_case_insensitive()
    {
        var code = await RealRouter().RunAsync(new[] { "INGEST", "--dry-run" }, SilentLogger());
        Assert.Equal(ExitCodes.Success, code);
    }

    [Fact]
    public void All_six_subcommands_are_registered()
    {
        var names = RealRouter().Commands.Select(c => c.Name).ToArray();
        Assert.Equal(
            new[] { "cluster", "ingest", "publish", "render", "review", "summarize" },
            names);
    }

    [Fact]
    public async Task Dry_run_flag_is_propagated_to_the_command()
    {
        var spy = new SpyCommand();
        var router = new CommandRouter(new IPipelineCommand[] { spy });

        await router.RunAsync(new[] { "spy", "--dry-run" }, SilentLogger());

        Assert.NotNull(spy.LastContext);
        Assert.True(spy.LastContext!.DryRun);
    }

    [Fact]
    public async Task Absent_dry_run_flag_defaults_to_false()
    {
        var spy = new SpyCommand();
        var router = new CommandRouter(new IPipelineCommand[] { spy });

        await router.RunAsync(new[] { "spy" }, SilentLogger());

        Assert.NotNull(spy.LastContext);
        Assert.False(spy.LastContext!.DryRun);
    }

    private sealed class SpyCommand : IPipelineCommand
    {
        public string Name => "spy";

        public string Description => "test double";

        public CommandContext? LastContext { get; private set; }

        public Task<int> ExecuteAsync(CommandContext context, CancellationToken cancellationToken)
        {
            LastContext = context;
            return Task.FromResult(ExitCodes.Success);
        }
    }
}
