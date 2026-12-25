using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Api.Scheduling;

public record SlotRules(
    int SessionMinutes,
    int StartIntervalMinutes,
    int BufferMinutes,
    int MinNoticeHours,
    int MaxDaysAhead,
    TimeZoneInfo TimeZone)
{
    public static SlotRules From(Settings s) => new(
        s.SessionMinutes,
        s.StartIntervalMinutes,
        s.BufferMinutes,
        s.MinNoticeHours,
        s.MaxDaysAhead,
        TimeZoneInfo.FindSystemTimeZoneById(s.TimeZone));
}

public record BusyInterval(DateTime StartUtc, DateTime EndUtc);

public record Slot(DateOnly LocalDate, TimeOnly LocalStart, DateTime StartUtc, DateTime EndUtc);

/// <summary>
/// Turns availability rules into bookable slots. Pure: no database, no clock,
/// so every rule can be unit tested.
///
/// Per local date: weekly ranges, minus Blocked overrides, plus Extra overrides,
/// cut into sessions starting every StartIntervalMinutes from each range start.
/// Then drop slots that are too soon, too far ahead, or clash with a booking
/// (bookings are padded by BufferMinutes on both sides).
/// </summary>
public static class SlotGenerator
{
    public static IReadOnlyList<Slot> Generate(
        SlotRules rules,
        IEnumerable<WeeklyAvailability> weekly,
        IEnumerable<AvailabilityOverride> overrides,
        IEnumerable<BusyInterval> busy,
        DateOnly fromLocal,
        DateOnly toLocal,
        DateTime nowUtc)
    {
        if (rules.SessionMinutes <= 0 || rules.StartIntervalMinutes <= 0)
            throw new ArgumentException("Session length and start interval must be positive.");

        var weeklyByDay = weekly.ToLookup(w => w.DayOfWeek);
        var overridesByDate = overrides.ToLookup(o => o.Date);
        var busyList = busy.ToList();

        var todayLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, rules.TimeZone));
        var lastBookableDate = todayLocal.AddDays(rules.MaxDaysAhead);
        var earliestStartUtc = nowUtc.AddHours(rules.MinNoticeHours);
        var session = TimeSpan.FromMinutes(rules.SessionMinutes);
        var step = TimeSpan.FromMinutes(rules.StartIntervalMinutes);
        var buffer = TimeSpan.FromMinutes(rules.BufferMinutes);

        if (fromLocal < todayLocal) fromLocal = todayLocal;
        if (toLocal > lastBookableDate) toLocal = lastBookableDate;

        var slots = new List<Slot>();
        for (var date = fromLocal; date <= toLocal; date = date.AddDays(1))
        {
            var ranges = RangesForDate(date, weeklyByDay[date.DayOfWeek], overridesByDate[date]);

            foreach (var (rangeStart, rangeEnd) in ranges)
            {
                for (var start = rangeStart; start + session <= rangeEnd; start += step)
                {
                    var localStart = date.ToDateTime(TimeOnly.MinValue).Add(start);
                    if (rules.TimeZone.IsInvalidTime(localStart)) continue; // skipped by a DST jump

                    var startUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, rules.TimeZone);
                    var endUtc = startUtc + session;

                    if (startUtc < earliestStartUtc) continue;
                    if (busyList.Any(b => startUtc < b.EndUtc + buffer && b.StartUtc - buffer < endUtc)) continue;

                    slots.Add(new Slot(date, TimeOnly.FromTimeSpan(start), startUtc, endUtc));
                }
            }
        }

        return slots;
    }

    /// <summary>Open time ranges for one date, as offsets from local midnight, sorted and non-overlapping.</summary>
    internal static List<(TimeSpan Start, TimeSpan End)> RangesForDate(
        DateOnly date,
        IEnumerable<WeeklyAvailability> weekly,
        IEnumerable<AvailabilityOverride> overrides)
    {
        var dayOverrides = overrides.Where(o => o.Date == date).ToList();

        if (dayOverrides.Any(o => o.Type == OverrideType.Blocked && o.StartTime is null))
        {
            // Whole day off; only explicit Extra hours remain.
            return Merge(dayOverrides
                .Where(o => o.Type == OverrideType.Extra)
                .Select(ToRange)
                .OfType<(TimeSpan, TimeSpan)>());
        }

        var ranges = Merge(weekly
            .Select(w => (Start: w.StartTime.ToTimeSpan(), End: ToEnd(w.EndTime)))
            .Concat(dayOverrides
                .Where(o => o.Type == OverrideType.Extra)
                .Select(ToRange)
                .OfType<(TimeSpan, TimeSpan)>()));

        foreach (var block in dayOverrides.Where(o => o.Type == OverrideType.Blocked).Select(ToRange))
        {
            if (block is { } b) ranges = Subtract(ranges, b);
        }

        return ranges;
    }

    // An end time of 00:00 means "until midnight".
    private static TimeSpan ToEnd(TimeOnly end) => end == TimeOnly.MinValue ? TimeSpan.FromDays(1) : end.ToTimeSpan();

    private static (TimeSpan Start, TimeSpan End)? ToRange(AvailabilityOverride o) =>
        o.StartTime is { } s && o.EndTime is { } e ? (s.ToTimeSpan(), ToEnd(e)) : null;

    private static List<(TimeSpan Start, TimeSpan End)> Merge(IEnumerable<(TimeSpan Start, TimeSpan End)> ranges)
    {
        var merged = new List<(TimeSpan Start, TimeSpan End)>();
        foreach (var r in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && r.Start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, r.End > merged[^1].End ? r.End : merged[^1].End);
            else
                merged.Add(r);
        }
        return merged;
    }

    private static List<(TimeSpan Start, TimeSpan End)> Subtract(
        List<(TimeSpan Start, TimeSpan End)> ranges, (TimeSpan Start, TimeSpan End) block)
    {
        var result = new List<(TimeSpan Start, TimeSpan End)>();
        foreach (var r in ranges)
        {
            if (block.End <= r.Start || block.Start >= r.End)
            {
                result.Add(r);
                continue;
            }
            if (block.Start > r.Start) result.Add((r.Start, block.Start));
            if (block.End < r.End) result.Add((block.End, r.End));
        }
        return result;
    }
}
