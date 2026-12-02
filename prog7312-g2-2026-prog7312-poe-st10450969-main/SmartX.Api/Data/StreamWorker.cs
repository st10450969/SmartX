namespace SmartX.Api.Data;

public class StreamWorker : BackgroundService
{
    private readonly StreamPipeline _pipeline;

    // The engine is a constructor parameter on purpose: it makes the container build it at startup, so it is
    // already listening for alerts from the very first packet instead of only after someone first asks for suggestions.
    public StreamWorker(StreamPipeline pipeline, RecommendationEngine engine)
    {
        _pipeline = pipeline;
        _ = engine;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            _pipeline.Drain();

            try
            {
                // Sleeps for up to 250 ms, but wakes at once when a critical packet arrives.
                await _pipeline.WaitForWorkAsync(TimeSpan.FromMilliseconds(250), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
