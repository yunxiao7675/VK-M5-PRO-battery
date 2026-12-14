using System;
using System.Threading;
using System.Threading.Tasks;

namespace VkMouseBattery
{
    internal interface IVkBatteryReader
    {
        DeviceReading Read();
    }

    internal sealed class BatteryMonitor : IDisposable
    {
        public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);
        private readonly IVkBatteryReader _reader;
        private readonly BatteryHistoryStore _history;
        private readonly LowBatteryAlertStateStore _alertStore;
        private readonly LowBatteryAlertGate _alertGate;
        private readonly SemaphoreSlim _pollGate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _cancellation = new CancellationTokenSource();
        private Task _loop;
        private int? _lastKnownBattery;
        private DateTimeOffset? _lastBatteryUpdateUtc;
        private bool? _lastOnline;
        private string _status = "正在连接接收器…";
        private BatterySnapshot _current;

        public event Action<BatterySnapshot> SnapshotChanged;
        public event Action<BatterySnapshot> LowBattery;
        public BatteryHistoryStore History { get { return _history; } }
        public BatterySnapshot Current { get { lock (this) return _current; } }

        public BatteryMonitor(IVkBatteryReader reader, BatteryHistoryStore history, LowBatteryAlertStateStore alertStore)
        {
            _reader = reader ?? throw new ArgumentNullException("reader");
            _history = history ?? throw new ArgumentNullException("history");
            _alertStore = alertStore ?? throw new ArgumentNullException("alertStore");
            _alertGate = new LowBatteryAlertGate(_alertStore.LoadArmed());
            _current = BatterySnapshot.Initial(DateTimeOffset.UtcNow);
        }

        public void Start()
        {
            if (_loop != null) return;
            _loop = Task.Run((Func<Task>)PollLoopAsync);
        }

        public async Task RefreshNowAsync()
        {
            if (_cancellation.IsCancellationRequested) return;
            await _pollGate.WaitAsync(_cancellation.Token).ConfigureAwait(false);
            try
            {
                DeviceReading reading = await Task.Run(() => _reader.Read(), _cancellation.Token).ConfigureAwait(false);
                ApplyReading(reading ?? DeviceReading.Unavailable("未收到接收器响应"));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                ApplyReading(DeviceReading.Unavailable("读取失败：" + ex.Message));
            }
            finally { _pollGate.Release(); }
        }

        private async Task PollLoopAsync()
        {
            while (!_cancellation.IsCancellationRequested)
            {
                try { await RefreshNowAsync().ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                try { await Task.Delay(PollInterval, _cancellation.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }

        private void ApplyReading(DeviceReading reading)
        {
            DateTimeOffset now = DateTimeOffset.UtcNow;
            BatterySnapshot snapshot;
            bool alert;
            lock (this)
            {
                if (reading.BatteryPercent.HasValue && reading.BatteryIsFresh)
                {
                    _lastKnownBattery = reading.BatteryPercent;
                    _lastBatteryUpdateUtc = now;
                }
                if (reading.IsOnline.HasValue) _lastOnline = reading.IsOnline;
                _status = reading.Status;
                snapshot = new BatterySnapshot(now, _lastBatteryUpdateUtc, _lastKnownBattery,
                    _lastOnline, reading.BatteryIsFresh && reading.BatteryPercent.HasValue, _status);
                _current = snapshot;
                bool wasArmed = _alertGate.IsArmed;
                alert = _alertGate.Observe(snapshot);
                if (wasArmed != _alertGate.IsArmed) _alertStore.SaveArmed(_alertGate.IsArmed);
            }
            try { _history.Record(snapshot); }
            catch { /* History I/O must not stop live tray updates. */ }
            Action<BatterySnapshot> changed = SnapshotChanged;
            if (changed != null)
            {
                try { changed(snapshot); }
                catch { }
            }
            if (alert)
            {
                Action<BatterySnapshot> low = LowBattery;
                if (low != null)
                {
                    try { low(snapshot); }
                    catch { }
                }
            }
        }

        public void Dispose()
        {
            _cancellation.Cancel();
            try { if (_loop != null) _loop.Wait(TimeSpan.FromSeconds(3)); }
            catch (AggregateException) { }
            _pollGate.Dispose();
            _cancellation.Dispose();
        }
    }
}
