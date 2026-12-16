using System.Diagnostics.Metrics;

namespace Nogginbox.MailForwarder.Tests;

/// <summary>
/// Records measurements from one meter, so tests running in parallel don't see each other's metrics.
/// </summary>
internal sealed class MetricRecorder : IDisposable
{
	private readonly MeterListener _listener = new();
	private readonly List<(string Name, long Value, Dictionary<string, object?> Tags)> _measurements = [];

	public MetricRecorder(Meter meter)
	{
		_listener.InstrumentPublished = (instrument, listener) =>
		{
			if (instrument.Meter == meter)
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
		{
			var tagDictionary = new Dictionary<string, object?>();
			foreach (var tag in tags)
			{
				tagDictionary[tag.Key] = tag.Value;
			}
			lock (_measurements)
			{
				_measurements.Add((instrument.Name, value, tagDictionary));
			}
		});
		_listener.Start();
	}

	/// <summary>
	/// The total for a metric, optionally only counting measurements with matching tags.
	/// </summary>
	public long Total(string name, params (string Key, string Value)[] tags)
	{
		lock (_measurements)
		{
			return _measurements
				.Where(m => m.Name == name)
				.Where(m => tags.All(t => m.Tags.TryGetValue(t.Key, out var value) && Equals(value, t.Value)))
				.Sum(m => m.Value);
		}
	}

	/// <summary>
	/// The tags of every measurement for a metric.
	/// </summary>
	public IReadOnlyList<Dictionary<string, object?>> TagsFor(string name)
	{
		lock (_measurements)
		{
			return _measurements.Where(m => m.Name == name).Select(m => m.Tags).ToList();
		}
	}

	public void Dispose() => _listener.Dispose();
}
