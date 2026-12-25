using AmnaScheduler.Api.Domain;
using AmnaScheduler.Api.Scheduling;

namespace AmnaScheduler.Tests;

public class SlotGeneratorTests
{
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    // Friday 1 Jan 2027, 08:00 in Cairo (UTC+2 in winter).
    private static readonly DateTime NowUtc = new(2027, 1, 1, 6, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Sunday = new(2027, 1, 3);
    private static readonly DateOnly Monday = new(2027, 1, 4);

    private static SlotRules Rules(int session = 60, int interval = 60, int buffer = 0, int notice = 12, int maxDays = 30) =>
        new(session, interval, buffer, notice, maxDays, Cairo);

    private static WeeklyAvailability Weekly(DayOfWeek day, int startH, int startM, int endH, int endM) =>
        new() { DayOfWeek = day, StartTime = new(startH, startM), EndTime = new(endH, endM) };

    private static readonly WeeklyAvailability[] SundayMorning = [Weekly(DayOfWeek.Sunday, 10, 0, 14, 0)];

    private static IReadOnlyList<Slot> Generate(
        SlotRules rules,
        IEnumerable<WeeklyAvailability>? weekly = null,
        IEnumerable<AvailabilityOverride>? overrides = null,
        IEnumerable<BusyInterval>? busy = null,
        DateOnly? from = null,
        DateOnly? to = null,
        DateTime? now = null) =>
        SlotGenerator.Generate(rules, weekly ?? SundayMorning, overrides ?? [], busy ?? [],
            from ?? Sunday, to ?? from ?? Sunday, now ?? NowUtc);

    private static string[] Starts(IEnumerable<Slot> slots) => slots.Select(s => s.LocalStart.ToString("HH:mm")).ToArray();

    private static BusyInterval BookingAt(DateOnly date, int hour, int minutes = 60)
    {
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(new TimeOnly(hour, 0)), Cairo);
        return new BusyInterval(startUtc, startUtc.AddMinutes(minutes));
    }

    [Fact]
    public void Cuts_weekly_range_into_hourly_sessions()
    {
        Assert.Equal(["10:00", "11:00", "12:00", "13:00"], Starts(Generate(Rules())));
    }

    [Fact]
    public void Day_without_weekly_hours_has_no_slots()
    {
        Assert.Empty(Generate(Rules(), from: Monday));
    }

    [Fact]
    public void Session_must_fit_inside_the_range()
    {
        var weekly = new[] { Weekly(DayOfWeek.Sunday, 10, 0, 12, 30) };
        Assert.Equal(["10:00", "11:00"], Starts(Generate(Rules(), weekly)));
    }

    [Fact]
    public void Half_hour_start_interval_offers_more_start_times()
    {
        var weekly = new[] { Weekly(DayOfWeek.Sunday, 10, 0, 12, 0) };
        Assert.Equal(["10:00", "10:30", "11:00"], Starts(Generate(Rules(interval: 30), weekly)));
    }

    [Fact]
    public void Several_ranges_on_one_day_are_all_used()
    {
        var weekly = new[] { Weekly(DayOfWeek.Sunday, 18, 0, 20, 0), Weekly(DayOfWeek.Sunday, 10, 0, 11, 0) };
        Assert.Equal(["10:00", "18:00", "19:00"], Starts(Generate(Rules(), weekly)));
    }

    [Fact]
    public void Overlapping_weekly_ranges_are_merged()
    {
        var weekly = new[] { Weekly(DayOfWeek.Sunday, 10, 0, 12, 0), Weekly(DayOfWeek.Sunday, 11, 30, 13, 0) };
        Assert.Equal(["10:00", "11:00", "12:00"], Starts(Generate(Rules(), weekly)));
    }

    [Fact]
    public void Range_ending_at_midnight_runs_until_end_of_day()
    {
        var weekly = new[] { Weekly(DayOfWeek.Sunday, 22, 0, 0, 0) };
        Assert.Equal(["22:00", "23:00"], Starts(Generate(Rules(), weekly)));
    }

    [Fact]
    public void Whole_day_block_removes_all_slots()
    {
        var blocked = new AvailabilityOverride { Date = Sunday, Type = OverrideType.Blocked };
        Assert.Empty(Generate(Rules(), overrides: [blocked]));
    }

    [Fact]
    public void Partial_block_removes_only_that_time()
    {
        var blocked = new AvailabilityOverride { Date = Sunday, Type = OverrideType.Blocked, StartTime = new(11, 0), EndTime = new(12, 0) };
        Assert.Equal(["10:00", "12:00", "13:00"], Starts(Generate(Rules(), overrides: [blocked])));
    }

    [Fact]
    public void Block_on_another_date_has_no_effect()
    {
        var blocked = new AvailabilityOverride { Date = Monday, Type = OverrideType.Blocked };
        Assert.Equal(4, Generate(Rules(), overrides: [blocked]).Count);
    }

    [Fact]
    public void Extra_hours_open_a_day_without_weekly_hours()
    {
        var extra = new AvailabilityOverride { Date = Monday, Type = OverrideType.Extra, StartTime = new(18, 0), EndTime = new(20, 0) };
        Assert.Equal(["18:00", "19:00"], Starts(Generate(Rules(), overrides: [extra], from: Monday)));
    }

    [Fact]
    public void Extra_hours_extend_weekly_hours()
    {
        var extra = new AvailabilityOverride { Date = Sunday, Type = OverrideType.Extra, StartTime = new(14, 0), EndTime = new(16, 0) };
        Assert.Equal(["10:00", "11:00", "12:00", "13:00", "14:00", "15:00"], Starts(Generate(Rules(), overrides: [extra])));
    }

    [Fact]
    public void Whole_day_block_keeps_explicit_extra_hours()
    {
        AvailabilityOverride[] overrides =
        [
            new() { Date = Sunday, Type = OverrideType.Blocked },
            new() { Date = Sunday, Type = OverrideType.Extra, StartTime = new(19, 0), EndTime = new(20, 0) },
        ];
        Assert.Equal(["19:00"], Starts(Generate(Rules(), overrides: overrides)));
    }

    [Fact]
    public void Booked_slot_is_removed()
    {
        Assert.Equal(["10:00", "12:00", "13:00"], Starts(Generate(Rules(), busy: [BookingAt(Sunday, 11)])));
    }

    [Fact]
    public void Buffer_keeps_a_gap_around_bookings()
    {
        Assert.Equal(["13:00"], Starts(Generate(Rules(buffer: 15), busy: [BookingAt(Sunday, 11)])));
    }

    [Fact]
    public void Booking_on_another_day_has_no_effect()
    {
        Assert.Equal(4, Generate(Rules(), busy: [BookingAt(Monday, 11)]).Count);
    }

    [Fact]
    public void Slots_inside_minimum_notice_are_hidden()
    {
        // Sunday 10:00 Cairo = 08:00 UTC. Now is Saturday 23:00 Cairo, so 12h notice reaches Sunday 11:00.
        var now = new DateTime(2027, 1, 2, 21, 0, 0, DateTimeKind.Utc);
        Assert.Equal(["11:00", "12:00", "13:00"], Starts(Generate(Rules(notice: 12), now: now)));
    }

    [Fact]
    public void Past_dates_are_never_returned()
    {
        var now = new DateTime(2027, 1, 4, 6, 0, 0, DateTimeKind.Utc); // Monday
        Assert.Empty(Generate(Rules(notice: 0), from: Sunday, now: now));
    }

    [Fact]
    public void Dates_beyond_booking_horizon_are_hidden()
    {
        // Today is Friday 1 Jan; with a 3-day horizon Sunday 3rd is allowed but Sunday 10th is not.
        var slots = Generate(Rules(maxDays: 3), from: Sunday, to: Sunday.AddDays(7));
        Assert.All(slots, s => Assert.Equal(Sunday, s.LocalDate));
        Assert.Equal(4, slots.Count);
    }

    [Fact]
    public void Each_weekday_repeats_across_a_range()
    {
        var slots = Generate(Rules(), from: Sunday, to: Sunday.AddDays(14));
        Assert.Equal([Sunday, Sunday.AddDays(7), Sunday.AddDays(14)], slots.Select(s => s.LocalDate).Distinct());
    }

    [Fact]
    public void Times_are_converted_to_utc_using_cairo_time()
    {
        var first = Generate(Rules()).First();
        var expectedOffset = Cairo.GetUtcOffset(Sunday.ToDateTime(new TimeOnly(10, 0)));
        Assert.Equal(Sunday.ToDateTime(new TimeOnly(10, 0)) - expectedOffset, first.StartUtc);
        Assert.Equal(first.StartUtc.AddHours(1), first.EndUtc);
        Assert.Equal(DateTimeKind.Utc, first.StartUtc.Kind);
    }

    [Fact]
    public void Local_times_skipped_by_daylight_saving_are_not_offered()
    {
        // Find the first local hour of 2027 that does not exist in Cairo (clocks jump forward).
        var local = new DateTime(2027, 1, 1);
        while (!Cairo.IsInvalidTime(local) && local.Year == 2027) local = local.AddHours(1);
        if (local.Year != 2027) return; // no DST transition in this time zone data

        var date = DateOnly.FromDateTime(local);
        var hour = local.Hour;
        var weekly = new[] { Weekly(date.DayOfWeek, hour, 0, hour + 2, 0) };
        var nowUtc = TimeZoneInfo.ConvertTimeToUtc(date.AddDays(-2).ToDateTime(TimeOnly.MinValue), Cairo);

        var slots = Generate(Rules(), weekly, from: date, now: nowUtc);

        Assert.DoesNotContain(slots, s => s.LocalStart.Hour == hour);
        Assert.Contains(slots, s => s.LocalStart.Hour == hour + 1);
    }

    [Fact]
    public void Invalid_rules_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => Generate(Rules(session: 0)));
    }
}
