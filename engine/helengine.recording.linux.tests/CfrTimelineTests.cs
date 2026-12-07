namespace helengine.recording.linux.tests;

/// <summary>Checks exact rational slot deadlines, frame limits and lag rounding.</summary>
public sealed class CfrTimelineTests {
    /// <summary>A duration produces ceil(D*60) slots.</summary>
    [Fact] public void FrameLimitIsCeilingOfSixtyTimesDuration() {
        Assert.Equal(480, new CfrTimeline(0, 1_000_000_000, TimeSpan.FromSeconds(8)).FrameLimit);
        Assert.Equal(1, new CfrTimeline(0, 1_000_000_000, TimeSpan.FromTicks(1)).FrameLimit);
        Assert.Equal(61, new CfrTimeline(0, 1_000_000_000, TimeSpan.FromSeconds(1) + TimeSpan.FromTicks(1)).FrameLimit);
        Assert.Null(new CfrTimeline(0, 1_000_000_000, null).FrameLimit);
    }
    /// <summary>Deadlines never accumulate rounding error over long recordings.</summary>
    [Fact] public void DeadlinesAreExactFloors() {
        var timeline = new CfrTimeline(100, 1_000_000_000, null);
        Assert.Equal(100, timeline.GetDeadlineCounter(0)); Assert.Equal(16_666_766, timeline.GetDeadlineCounter(1));
        Assert.Equal(100 + 3600L * 1_000_000_000, timeline.GetDeadlineCounter(216_000));
    }
    /// <summary>Lag is zero on time and rounded upward when late.</summary>
    [Fact] public void LagRoundsUpward() {
        var timeline = new CfrTimeline(0, 60_000, null);
        Assert.Equal(TimeSpan.Zero, timeline.GetLag(1000, 1)); Assert.Equal(TimeSpan.FromTicks(167), timeline.GetLag(1001, 1));
        Assert.Equal(TimeSpan.FromMilliseconds(250), timeline.GetLag(15_000, 0));
    }
}
