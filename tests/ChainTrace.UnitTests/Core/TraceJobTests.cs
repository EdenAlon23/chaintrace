using ChainTrace.Core.Tracing;

namespace ChainTrace.UnitTests.Core;

public class TraceJobTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    private static TraceJob NewJob() =>
        TraceJob.Create(Guid.NewGuid(), TraceSeedType.Address, "0x" + new string('a', 40), 2, 25, null, null, Now);

    [Theory]
    [InlineData(0, 25)]
    [InlineData(3, 25)]
    [InlineData(1, 0)]
    [InlineData(1, 26)]
    public void Depth_and_fan_out_are_bounded(int depth, int fanout) =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            TraceJob.Create(Guid.NewGuid(), TraceSeedType.Address, "0x" + new string('a', 40), depth, fanout, null, null, Now));

    [Fact]
    public void Reversed_block_range_is_rejected() =>
        Assert.Throws<ArgumentException>(() =>
            TraceJob.Create(Guid.NewGuid(), TraceSeedType.Address, "0x" + new string('a', 40), 1, 1, 10, 5, Now));

    [Fact]
    public void Running_job_is_claimable_again_only_after_its_lease_expires()
    {
        var job = NewJob();
        job.Start(Now, Lease);
        Assert.False(job.IsClaimable(Now.AddMinutes(9)));
        Assert.True(job.IsClaimable(Now.AddMinutes(10)));
    }

    [Fact]
    public void Failed_attempts_retry_until_the_limit_then_fail_for_good()
    {
        var job = NewJob();
        for (var attempt = 1; attempt < TraceJob.MaxAttempts; attempt++)
        {
            job.Start(Now, Lease);
            job.Fail("upstream down", Now);
            Assert.Equal(TraceJobStatus.Pending, job.Status);
        }

        job.Start(Now, Lease);
        job.Fail("upstream down", Now);
        Assert.Equal(TraceJobStatus.Failed, job.Status);
        Assert.False(job.IsClaimable(Now.AddDays(1)));
    }

    [Fact]
    public void Abandon_fails_at_once()
    {
        var job = NewJob();
        job.Start(Now, Lease);
        job.Abandon("seed not found", Now);
        Assert.Equal((TraceJobStatus.Failed, 1), (job.Status, job.Attempts));
    }

    [Fact]
    public void Partial_flag_never_resets()
    {
        var job = NewJob();
        job.Start(Now, Lease);
        job.RecordProgress(1, partial: true);
        job.RecordProgress(2, partial: false);
        Assert.True(job.IsPartial);
    }

    [Fact]
    public void Error_is_capped()
    {
        var job = NewJob();
        job.Start(Now, Lease);
        job.Fail(new string('x', 2000), Now);
        Assert.Equal(TraceJob.MaxErrorLength, job.Error!.Length);
    }

    [Fact]
    public void Completing_a_job_that_is_not_running_is_a_bug() =>
        Assert.Throws<InvalidOperationException>(() => NewJob().Complete(Now));
}
