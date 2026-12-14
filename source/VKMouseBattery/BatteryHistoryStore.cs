using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace VkMouseBattery
{
    internal sealed class BatteryHistoryStore
    {
        public static readonly TimeSpan Retention = TimeSpan.FromDays(7);
        public static readonly TimeSpan MinimumSampleInterval = TimeSpan.FromMinutes(1);
        private readonly string _path;
        private readonly object _gate = new object();
        private List<BatteryHistoryPoint> _points;
        private DateTimeOffset? _lastWriteUtc;
        private BatteryHistoryPoint _lastPoint;

        public BatteryHistoryStore(string path)
        {
            _path = path;
            _points = LoadFile(path);
            if (_points.Count > 0)
            {
                _lastPoint = _points[_points.Count - 1];
                _lastWriteUtc = _lastPoint.SampledAtUtc;
            }
        }

        public string FilePath { get { return _path; } }

        public bool Record(BatterySnapshot snapshot)
        {
            if (snapshot == null) return false;
            lock (_gate)
            {
                Prune(snapshot.SampledAtUtc);
                var point = new BatteryHistoryPoint(snapshot.SampledAtUtc, snapshot.BatteryPercent,
                    snapshot.IsOnline, snapshot.BatteryIsFresh);
                bool stateChanged = _lastPoint == null ||
                    _lastPoint.BatteryPercent != point.BatteryPercent ||
                    _lastPoint.IsOnline != point.IsOnline ||
                    _lastPoint.BatteryIsFresh != point.BatteryIsFresh;
                bool timeElapsed = !_lastWriteUtc.HasValue ||
                    point.SampledAtUtc - _lastWriteUtc.Value >= MinimumSampleInterval;
                if (!stateChanged && !timeElapsed) return false;
                Append(point);
                _points.Add(point);
                _lastPoint = point;
                _lastWriteUtc = point.SampledAtUtc;
                return true;
            }
        }

        public IList<BatteryHistoryPoint> GetRecent(DateTimeOffset nowUtc)
        {
            lock (_gate)
            {
                Prune(nowUtc);
                return _points.ToList().AsReadOnly();
            }
        }

        private void Prune(DateTimeOffset nowUtc)
        {
            DateTimeOffset cutoff = nowUtc.ToUniversalTime() - Retention;
            if (_points.Count == 0 || _points[0].SampledAtUtc >= cutoff) return;
            _points = _points.Where(p => p.SampledAtUtc >= cutoff).ToList();
            _lastPoint = _points.Count > 0 ? _points[_points.Count - 1] : null;
            _lastWriteUtc = _lastPoint == null ? (DateTimeOffset?)null : _lastPoint.SampledAtUtc;
            RewriteFile();
        }

        private void Append(BatteryHistoryPoint point)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            bool addHeader = !File.Exists(_path) || new FileInfo(_path).Length == 0;
            using (var writer = new StreamWriter(_path, true, new UTF8Encoding(false)))
            {
                if (addHeader) writer.WriteLine("timestampUtc,batteryPercent,isOnline,batteryFresh");
                writer.WriteLine(Format(point));
            }
        }

        private void RewriteFile()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            string temp = _path + ".tmp";
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("timestampUtc,batteryPercent,isOnline,batteryFresh");
                foreach (BatteryHistoryPoint point in _points) writer.WriteLine(Format(point));
            }
            if (File.Exists(_path)) File.Replace(temp, _path, null);
            else File.Move(temp, _path);
        }

        private static string Format(BatteryHistoryPoint point)
        {
            string percent = point.BatteryPercent.HasValue ? point.BatteryPercent.Value.ToString(CultureInfo.InvariantCulture) : "";
            string online = point.IsOnline.HasValue ? (point.IsOnline.Value ? "true" : "false") : "";
            return String.Join(",", point.SampledAtUtc.ToString("O", CultureInfo.InvariantCulture), percent,
                online, point.BatteryIsFresh ? "true" : "false");
        }

        private static List<BatteryHistoryPoint> LoadFile(string path)
        {
            var points = new List<BatteryHistoryPoint>();
            if (!File.Exists(path)) return points;
            try
            {
                foreach (string line in File.ReadLines(path).Skip(1))
                {
                    string[] fields = line.Split(',');
                    if (fields.Length != 4) continue;
                    DateTimeOffset timestamp;
                    if (!DateTimeOffset.TryParse(fields[0], CultureInfo.InvariantCulture,
                        DateTimeStyles.RoundtripKind, out timestamp)) continue;
                    int batteryValue;
                    int? battery = null;
                    if (!String.IsNullOrWhiteSpace(fields[1]))
                    {
                        if (!Int32.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out batteryValue) || batteryValue < 0 || batteryValue > 100) continue;
                        battery = batteryValue;
                    }
                    bool? online = null;
                    if (fields[2] == "true") online = true;
                    else if (fields[2] == "false") online = false;
                    bool fresh = fields[3] == "true";
                    points.Add(new BatteryHistoryPoint(timestamp, battery, online, fresh));
                }
            }
            catch { return new List<BatteryHistoryPoint>(); }
            return points.OrderBy(p => p.SampledAtUtc).ToList();
        }
    }
}
