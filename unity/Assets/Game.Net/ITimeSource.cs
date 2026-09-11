namespace Game.Net
{
    public interface ITimeSource
    {
        double Seconds { get; }
    }

    public sealed class ManualTimeSource : ITimeSource
    {
        public double Seconds { get; set; }
    }

    public sealed class StopwatchTimeSource : ITimeSource
    {
        readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
        public double Seconds => _sw.Elapsed.TotalSeconds;
    }
}
