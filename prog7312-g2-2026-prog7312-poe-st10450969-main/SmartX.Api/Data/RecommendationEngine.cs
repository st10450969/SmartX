using System.Text.RegularExpressions;
using SmartX.Api.Models;

namespace SmartX.Api.Data;

// Learns from what operators do and turns it into suggestions they can act on in one click.
//
// Four kinds of pattern are tracked, each as a count that fades with a 10-minute half-life, so recent
// behaviour outweighs old habits:
//   follow-ups   what the operator did within two minutes of a device alerting
//   transitions  what they usually do after one action (first order)
//   sequences    what they do after two actions in a row (second order, more specific)
//   co-alerts    which devices tend to alert within a minute of each other
// Accepting a suggestion strengthens it; dismissing one weakens it.
public class RecommendationEngine
{
    private const int MaxActions = 200;
    private const int MaxAlerts = 100;
    private const char TargetActionSeparator = '\u001f';
    private const char PairSeparator = '\u001e';
    private static readonly TimeSpan FollowUpWindow = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan CoAlertWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan HalfLife = TimeSpan.FromMinutes(10);
    private static readonly Regex MacLike = new(@"^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$");

    private sealed class Stat
    {
        public int Count;
        public double Weight;
        public DateTime Updated;

        public double Current(DateTime now) => Weight * Math.Pow(0.5, (now - Updated).TotalSeconds / HalfLife.TotalSeconds);

        public void Hit(DateTime now)
        {
            Weight = Current(now) + 1;
            Updated = now;
            Count++;
        }
    }

    private readonly object _sync = new();
    private readonly StreamPipeline _pipeline;
    private readonly List<UserAction> _actions = new();
    private readonly List<(string Mac, DateTime At)> _alerts = new();

    private readonly Dictionary<string, Dictionary<string, Stat>> _followUps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, Stat>> _transitions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, Stat>> _sequences = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, Stat>> _coAlerts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _feedback = new();

    private string? _previous1;
    private string? _previous2;

    public RecommendationEngine(StreamPipeline pipeline)
    {
        _pipeline = pipeline;
        _pipeline.AlertRaised += OnAlert;
    }

    private static string Key(string target, string? action) => action is null ? target : target + TargetActionSeparator + action;

    private static (string Target, string? Action) Split(string key)
    {
        var at = key.IndexOf(TargetActionSeparator);
        return at < 0 ? (key, null) : (key[..at], key[(at + 1)..]);
    }

    private static string Describe(string key)
    {
        var (target, action) = Split(key);
        return action is null ? target : $"{action} on {target}";
    }

    private static void Hit(Dictionary<string, Dictionary<string, Stat>> map, string from, string to, DateTime now)
    {
        if (!map.TryGetValue(from, out var inner))
        {
            inner = new Dictionary<string, Stat>(StringComparer.OrdinalIgnoreCase);
            map[from] = inner;
        }
        if (!inner.TryGetValue(to, out var stat))
        {
            stat = new Stat { Updated = now };
            inner[to] = stat;
        }
        stat.Hit(now);
    }

    // ---------- Learning ----------

    // Called by the pipeline (outside its lock) each time a device enters a fault.
    private void OnAlert(string mac, DateTime at, string kind)
    {
        lock (_sync)
        {
            // `mac` alerted shortly after each OTHER device; count each device once, however often it flapped.
            var counted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (other, otherAt) in _alerts)
            {
                if (other.Equals(mac, StringComparison.OrdinalIgnoreCase) || at < otherAt || at - otherAt > CoAlertWindow) continue;
                if (counted.Add(other)) Hit(_coAlerts, other, mac, at);
            }

            _alerts.Add((mac, at));
            if (_alerts.Count > MaxAlerts) _alerts.RemoveAt(0);
        }
    }

    // Records something the operator did: a deliberate search, or a command (with its ON/OFF action).
    public void Record(string kind, string target, string? action = null)
    {
        if (string.IsNullOrWhiteSpace(target)) return;
        target = target.Trim();
        var now = DateTime.UtcNow;
        var key = Key(target, action);

        lock (_sync)
        {
            _actions.Add(new UserAction { Kind = kind, Target = target, Action = action });
            if (_actions.Count > MaxActions) _actions.RemoveAt(0);

            // Credit this action to every device that alerted in the last two minutes, once per device.
            var credited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (mac, at) in _alerts)
            {
                if (now - at <= FollowUpWindow && !mac.Equals(target, StringComparison.OrdinalIgnoreCase) && credited.Add(mac))
                    Hit(_followUps, mac, key, now);
            }

            if (_previous1 is not null && !_previous1.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                Hit(_transitions, _previous1, key, now);
                if (_previous2 is not null) Hit(_sequences, _previous2 + PairSeparator + _previous1, key, now);
            }

            if (_previous1 is null || !_previous1.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                _previous2 = _previous1;
                _previous1 = key;
            }
        }
    }

    // The operator took a suggestion: trust that pattern more.
    public void Accept(string id)
    {
        lock (_sync)
        {
            _feedback[id] = Math.Min(1.5, Multiplier(id) * 1.25);
        }
    }

    // The operator waved it away: trust it less, and hide it once it falls low enough.
    public void Dismiss(string id)
    {
        lock (_sync)
        {
            _feedback[id] = Math.Max(0.05, Multiplier(id) * 0.5);
        }
    }

    private double Multiplier(string id) => _feedback.TryGetValue(id, out var m) ? m : 1.0;

    // ---------- Suggesting ----------

    public List<Suggestion> GetSuggestions()
    {
        var problems = _pipeline.ProblemDevices();
        var watching = _pipeline.WatchDevices();
        var now = DateTime.UtcNow;
        var found = new Dictionary<string, Suggestion>();

        lock (_sync)
        {
            Suggestion Make(string id, string type, string text, string? target, string? action, string reason, double confidence) => new()
            {
                Id = id, Type = type, Text = text, Target = target, Action = action, Reason = reason,
                Confidence = Math.Clamp(confidence * Multiplier(id), 0, 1),
            };

            void Offer(Suggestion s)
            {
                if (!found.TryGetValue(s.Id, out var existing) || s.Confidence > existing.Confidence) found[s.Id] = s;
            }

            // Turns one table of learned counts into "check X" and, when the operator clearly prefers one, "switch X ON/OFF".
            void OfferLearned(string lead, Dictionary<string, Stat> table, string reason, string source, double factor)
            {
                var total = table.Values.Sum(s => s.Current(now));
                var totalCount = table.Values.Sum(s => s.Count);
                if (total <= 0) return;

                var groups = table
                    .GroupBy(kv => Split(kv.Key).Target, StringComparer.OrdinalIgnoreCase)
                    .Select(g => new
                    {
                        Target = g.Key,
                        Weight = g.Sum(kv => kv.Value.Current(now)),
                        Count = g.Sum(kv => kv.Value.Count),
                        Commands = g.Where(kv => Split(kv.Key).Action is not null).ToList(),
                    })
                    .OrderByDescending(g => g.Weight)
                    .Take(2);

                foreach (var g in groups)
                {
                    var isDevice = MacLike.IsMatch(g.Target);
                    var verb = isDevice ? $"check {g.Target}" : $"search for \"{g.Target}\"";
                    Offer(Make($"check|{source}|{g.Target}", "Suggested Action",
                        $"{lead} you went on to {verb} ({g.Count} of {totalCount} times).",
                        g.Target, null, reason, factor * g.Weight / total));

                    var commandCount = g.Commands.Sum(kv => kv.Value.Count);
                    if (!isDevice || commandCount < 2) continue;

                    var best = g.Commands.OrderByDescending(kv => kv.Value.Current(now)).First();
                    var commandWeight = g.Commands.Sum(kv => kv.Value.Current(now));
                    if (best.Value.Current(now) / commandWeight < 0.6) continue; // no clear favourite

                    var action = Split(best.Key).Action!;
                    Offer(Make($"cmd|{source}|{g.Target}|{action}", "Suggested Action",
                        $"{lead} you switched {g.Target} {action} ({best.Value.Count} of {commandCount} commands).",
                        g.Target, action, reason, factor * best.Value.Current(now) / total));
                }
            }

            var problemMacs = problems.Select(p => p.Mac).ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var p in problems)
            {
                Offer(Make($"insight|{p.Mac}|{p.State}", "Automated Insight",
                    p.State == "Disconnected"
                        ? $"{p.Mac} at {p.Location} has stopped reporting."
                        : $"{p.Mac} at {p.Location} last read {p.LastValue:F1} {p.Unit}, far outside its normal range.",
                    p.Mac, null, "The device is in a fault state right now.", 1.0));

                if (_followUps.TryGetValue(p.Mac, out var afterAlert))
                    OfferLearned($"When {p.Mac} alerted before,", afterAlert, "what you did after this device's earlier alerts", p.Mac, 1.0);

                if (_coAlerts.TryGetValue(p.Mac, out var together))
                {
                    var togetherTotal = together.Values.Sum(s => s.Current(now));
                    foreach (var (other, stat) in together.OrderByDescending(kv => kv.Value.Current(now)).Take(2))
                    {
                        if (problemMacs.Contains(other) || togetherTotal <= 0) continue;
                        Offer(Make($"co|{p.Mac}|{other}", "Automated Insight",
                            $"{other} has alerted within a minute of {p.Mac} {stat.Count} time{(stat.Count == 1 ? "" : "s")} before. Check it now.",
                            other, null, "alert correlation between devices", 0.9 * stat.Current(now) / togetherTotal));
                    }
                }
            }

            foreach (var w in watching)
            {
                if (problemMacs.Contains(w.Mac)) continue;
                Offer(Make($"watch|{w.Mac}", "Automated Insight",
                    $"{w.Mac} at {w.Location} read {w.LastValue:F1} {w.Unit}, {Math.Abs(w.Deviation):F1} standard deviations from its recent mean. It is approaching its limit.",
                    w.Mac, null, "early warning before a fault", 0.55));
            }

            if (_previous1 is not null && _transitions.TryGetValue(_previous1, out var afterOne))
                OfferLearned($"After {Describe(_previous1)},", afterOne, "your usual next step", "next", 0.9);

            if (_previous1 is not null && _previous2 is not null && _sequences.TryGetValue(_previous2 + PairSeparator + _previous1, out var afterTwo))
                OfferLearned($"After {Describe(_previous2)} then {Describe(_previous1)},", afterTwo, "your usual next step after this two-step sequence", "next", 1.0);
        }

        return found.Values
            .Where(s => s.Confidence >= 0.15)
            .OrderByDescending(s => s.Confidence)
            .ThenBy(s => s.Type == "Automated Insight" ? 0 : 1)
            .Take(10)
            .ToList();
    }

    // What has been learned so far, for the "learned patterns" panel.
    public object Patterns()
    {
        var now = DateTime.UtcNow;
        lock (_sync)
        {
            object Flatten(Dictionary<string, Dictionary<string, Stat>> table, Func<string, string> label) =>
                table.SelectMany(from => from.Value.Select(to => new
                    {
                        from = label(from.Key),
                        to = Describe(to.Key),
                        count = to.Value.Count,
                        strength = Math.Round(to.Value.Current(now), 2),
                    }))
                    .OrderByDescending(r => r.strength)
                    .Take(6)
                    .ToList();

            return new
            {
                actionsRecorded = _actions.Count,
                alertsSeen = _alerts.Count,
                afterAlerts = Flatten(_followUps, k => k),
                nextSteps = Flatten(_transitions, Describe),
                sequences = Flatten(_sequences, k => string.Join(" then ", k.Split(PairSeparator).Select(Describe))),
                alertsTogether = Flatten(_coAlerts, k => k),
            };
        }
    }
}
