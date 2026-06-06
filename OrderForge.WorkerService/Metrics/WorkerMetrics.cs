using System.Diagnostics.Metrics;

namespace OrderForge.WorkerService.Metrics;

public sealed class WorkerMetrics
{
    private readonly Counter<long> _jobsSuccess;
    private readonly Counter<long> _jobsFailed;
    private readonly Histogram<double> _jobDuration;
    private readonly UpDownCounter<long> _jobsInFlight;

    public WorkerMetrics(IMeterFactory meterFactory)
    {
        var meter = meterFactory.Create("OrderForge.WorkerService");

        _jobsSuccess = meter.CreateCounter<long>(
            "worker.jobs.success",
            unit: "{jobs}",
            description: "Number of successfully processed background jobs");

        _jobsFailed = meter.CreateCounter<long>(
            "worker.jobs.failed",
            unit: "{jobs}",
            description: "Number of failed background jobs");

        _jobDuration = meter.CreateHistogram<double>(
            "worker.job.duration",
            unit: "ms",
            description: "Duration of background job execution");

        _jobsInFlight = meter.CreateUpDownCounter<long>(
            "worker.jobs.in_flight",
            unit: "{jobs}",
            description: "Number of jobs currently being processed");
    }

    public void RecordJobSuccess(string region, double elapsedMs)
    {
        _jobsSuccess.Add(1, new KeyValuePair<string, object?>("region", region));
        _jobDuration.Record(elapsedMs, new KeyValuePair<string, object?>("region", region));
    }

    public void RecordJobFailure(string region, string exceptionType) =>
        _jobsFailed.Add(1,
            new KeyValuePair<string, object?>("region", region),
            new KeyValuePair<string, object?>("exception.type", exceptionType));

    public void IncrementInFlight() => _jobsInFlight.Add(1);
    public void DecrementInFlight() => _jobsInFlight.Add(-1);
}
