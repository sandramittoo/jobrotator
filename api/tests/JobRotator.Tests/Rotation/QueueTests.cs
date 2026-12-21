using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Tests.Infrastructure;
using Xunit;

namespace JobRotator.Tests.Rotation;

public class QueueTests
{
    private static DateTimeOffset Toronto(int y, int m, int d, int hour, int minute = 0)
    {
        var local = new DateTime(y, m, d, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, BusinessClock.Zone.GetUtcOffset(local));
    }

    private static Member Person(int n, Func<Member, Member>? with = null)
    {
        var member = Fixtures.Member(m => m with { Id = Fixtures.Id(n), Joined = Fixtures.Now.AddDays(-n) });
        return with?.Invoke(member) ?? member;
    }

    private static Opening OpenWith(int spots, params QueueState[] states) =>
        Fixtures.Opening(o => o with
        {
            Spots = spots,
            Queue = states.Select((s, i) => Fixtures.QueueEntry(Fixtures.Id(i + 1), e => e with { State = s })).ToList(),
        });

    private static QueueState[] States(Opening o) => o.Queue.Select(e => e.State).ToArray();

    [Fact]
    public void Window_is_two_hours_for_same_day_cover()
    {
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 12, 17) });
        Assert.Equal(2, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 7)));
    }

    [Fact]
    public void Window_is_two_hours_when_start_is_already_past()
    {
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 12, 10) });
        Assert.Equal(2, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 7)));
    }

    [Fact]
    public void Window_caps_at_48()
    {
        var o = Fixtures.Opening(x => x with { Start = Fixtures.Today.AddDays(10) });
        Assert.Equal(48, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 8)));
    }

    [Fact]
    public void Window_is_half_the_time_left()
    {
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 12, 18) });
        Assert.Equal(12, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 8)));
    }

    [Fact]
    public void Window_has_a_four_hour_floor()
    {
        // 13 hours left: half is 6; 13h ahead of 08:00 is 19:00 the day before.
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 12, 18) });
        Assert.Equal(6, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 19)));
        // 12h 1m left is just over the same-day cut-off: half is 6, still above the floor.
        Assert.Equal(6, Queue.OfferWindowHours(o, Toronto(2026, 12, 17, 19, 59)));
    }

    [Fact]
    public void Window_uses_toronto_not_utc()
    {
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 12, 18) });
        var now = new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.Zero); // 08:00 EST
        Assert.Equal(12, Queue.OfferWindowHours(o, now));
    }

    [Fact]
    public void Window_uses_the_toronto_offset_across_a_dst_change()
    {
        // Clocks go forward on 2026-03-08. Work starts that day at 08:00 EDT (12:00Z), not 08:00 EST (13:00Z).
        var o = Fixtures.Opening(x => x with { Start = new DateOnly(2026, 3, 8) });
        Assert.Equal(TimeSpan.FromHours(-4), BusinessClock.StartOfWork(o.Start).Offset);
        Assert.Equal(TimeSpan.FromHours(-5), BusinessClock.StartOfWork(o.Start.AddDays(-1)).Offset);

        // Now is 03-07 10:00Z (05:00 EST): 26 real hours to 12:00Z, so floor(26 / 2) = 13.
        // Using the winter offset for the start would give 27 hours and 13 too, so pin a boundary:
        // at 03-07 11:00Z there are 25 hours left (floor 12); with the wrong offset there would be 26 (13).
        Assert.Equal(13, Queue.OfferWindowHours(o, new DateTimeOffset(2026, 3, 7, 10, 0, 0, TimeSpan.Zero)));
        Assert.Equal(12, Queue.OfferWindowHours(o, new DateTimeOffset(2026, 3, 7, 11, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void Business_clock_gives_toronto_date_and_start_of_work()
    {
        Assert.Equal(new DateOnly(2026, 12, 16), BusinessClock.Today(new DateTimeOffset(2026, 12, 17, 4, 59, 0, TimeSpan.Zero)));
        Assert.Equal(new DateOnly(2026, 12, 17), BusinessClock.Today(new DateTimeOffset(2026, 12, 17, 5, 0, 0, TimeSpan.Zero)));
        Assert.Equal(new DateTimeOffset(2026, 12, 17, 13, 0, 0, TimeSpan.Zero), BusinessClock.StartOfWork(new DateOnly(2026, 12, 17)));
    }

    [Fact]
    public void Order_is_tier_then_city_then_wait_then_joined()
    {
        var o = Fixtures.Opening();
        var second = Person(1, m => m with { Skills = [new Skill(Category.Tech, "x", 1), new Skill(Category.Culinary, "y", 1)] });
        var farAway = Person(2, m => m with { Location = Location.Ottawa, AnyLocation = true });
        var waitedLess = Person(3, m => m with { LastPlaced = Fixtures.Now.AddDays(-1) });
        var waitedMore = Person(4, m => m with { LastPlaced = Fixtures.Now.AddDays(-20) });
        var joinedLater = Person(5, m => m with { Joined = Fixtures.Now.AddDays(-3), LastPlaced = Fixtures.Now.AddDays(-20) });

        var line = Queue.Build(o, [second, farAway, waitedLess, joinedLater, waitedMore], Fixtures.Now);

        // Tie on wait between 4 and 5 is broken by Joined (4 joined earlier).
        Assert.Equal([Fixtures.Id(4), Fixtures.Id(5), Fixtures.Id(3), Fixtures.Id(2), Fixtures.Id(1)], line.Select(e => e.MemberId));
        Assert.Equal([0, 0, 0, 0, 1], line.Select(e => e.Tier));
        Assert.Equal([true, true, true, false, true], line.Select(e => e.SameCity));
        Assert.All(line, e => Assert.Equal(QueueState.Waiting, e.State));
    }

    [Fact]
    public void Order_does_not_depend_on_input_order_when_everything_ties()
    {
        var joined = Fixtures.Now.AddDays(-5);
        var a = Person(1, m => m with { Joined = joined });
        var b = Person(2, m => m with { Joined = joined });
        var c = Person(3, m => m with { Joined = joined });
        var o = Fixtures.Opening();

        var forward = Queue.Build(o, [a, b, c], Fixtures.Now).Select(e => e.MemberId);
        var backward = Queue.Build(o, [c, b, a], Fixtures.Now).Select(e => e.MemberId);

        Assert.Equal([Fixtures.Id(1), Fixtures.Id(2), Fixtures.Id(3)], forward);
        Assert.Equal(forward, backward);
    }

    [Fact]
    public void Plan_never_changes_order()
    {
        var joined = Fixtures.Now.AddDays(-9);
        var student = Person(1, m => m with { Plan = MembershipId.Student, Joined = joined.AddDays(3) });
        var standard = Person(2, m => m with { Plan = MembershipId.Standard, Joined = joined });
        var o = Fixtures.Opening();

        Assert.Equal([Fixtures.Id(2), Fixtures.Id(1)], Queue.Build(o, [student, standard], Fixtures.Now).Select(e => e.MemberId));
        var swapped = Queue.Build(o, [student with { Plan = MembershipId.Standard }, standard with { Plan = MembershipId.Student }], Fixtures.Now);
        Assert.Equal([Fixtures.Id(2), Fixtures.Id(1)], swapped.Select(e => e.MemberId));
    }

    [Fact]
    public void Settled_entries_keep_their_place_and_new_matches_join_behind()
    {
        var offered = Person(5);
        var newcomer = Person(1); // joined earliest of everyone eligible, would sort first if rebuilt from scratch
        var o = Fixtures.Opening(x => x with
        {
            Queue = [Fixtures.QueueEntry(offered.Id, e => e with { State = QueueState.Offered, OfferedAt = Fixtures.Now, RespondBy = Fixtures.Now.AddHours(2) })],
        });

        var line = Queue.Build(o, [newcomer, offered], Fixtures.Now);

        Assert.Equal([offered.Id, newcomer.Id], line.Select(e => e.MemberId));
        Assert.Equal(QueueState.Offered, line[0].State);
        Assert.Equal(Fixtures.Now, line[0].OfferedAt);
        Assert.Equal(QueueState.Waiting, line[1].State);
    }

    [Fact]
    public void Waiting_entries_are_rebuilt_not_kept()
    {
        var gone = Person(1);
        var o = Fixtures.Opening(x => x with { Queue = [Fixtures.QueueEntry(gone.Id)] });
        var stillThere = Person(2);

        Assert.Equal([stillThere.Id], Queue.Build(o, [stillThere], Fixtures.Now).Select(e => e.MemberId));
    }

    [Fact]
    public void Deleted_members_drop_from_settled()
    {
        var o = Fixtures.Opening(x => x with
        {
            Queue = [Fixtures.QueueEntry(Fixtures.Id(9), e => e with { State = QueueState.Accepted })],
        });

        Assert.Empty(Queue.Build(o, [Person(1, m => m with { Status = MemberStatus.Paused })], Fixtures.Now));
    }

    [Fact]
    public void Advance_offers_up_to_spots()
    {
        var o = OpenWith(2, QueueState.Waiting, QueueState.Waiting, QueueState.Waiting, QueueState.Waiting, QueueState.Waiting);
        var now = Toronto(2026, 12, 17, 8);

        var next = Queue.Advance(o, now);

        Assert.Equal([QueueState.Offered, QueueState.Offered, QueueState.Waiting, QueueState.Waiting, QueueState.Waiting], States(next));
        Assert.All(next.Queue.Take(2), e =>
        {
            Assert.Equal(now, e.OfferedAt);
            Assert.Equal(now.AddHours(Queue.OfferWindowHours(o, now)), e.RespondBy);
        });
        Assert.All(o.Queue, e => Assert.Equal(QueueState.Waiting, e.State)); // input untouched
    }

    [Fact]
    public void Advance_counts_existing_offers_against_spots()
    {
        var o = OpenWith(2, QueueState.Offered, QueueState.Waiting, QueueState.Waiting);
        o = o with { Queue = [o.Queue[0] with { RespondBy = Fixtures.Now.AddHours(5) }, .. o.Queue.Skip(1)] };

        Assert.Equal([QueueState.Offered, QueueState.Offered, QueueState.Waiting], States(Queue.Advance(o, Fixtures.Now)));
    }

    [Fact]
    public void Advance_expires_late_offers_and_offers_next()
    {
        var respondBy = Fixtures.Now.AddHours(-1);
        var o = OpenWith(1, QueueState.Offered, QueueState.Waiting);
        o = o with { Queue = [o.Queue[0] with { OfferedAt = respondBy.AddHours(-2), RespondBy = respondBy }, o.Queue[1]] };

        var next = Queue.Advance(o, Fixtures.Now);

        Assert.Equal([QueueState.Expired, QueueState.Offered], States(next));
        Assert.Equal(respondBy, next.Queue[0].RespondedAt);
        Assert.Equal(Fixtures.Now, next.Queue[1].OfferedAt);
    }

    [Fact]
    public void Offer_due_exactly_now_is_not_expired()
    {
        var o = OpenWith(1, QueueState.Offered);
        o = o with { Queue = [o.Queue[0] with { RespondBy = Fixtures.Now }] };

        Assert.Equal([QueueState.Offered], States(Queue.Advance(o, Fixtures.Now)));
    }

    [Fact]
    public void Filled_when_accepted_reaches_spots()
    {
        var o = OpenWith(2, QueueState.Accepted, QueueState.Accepted, QueueState.Waiting);

        var next = Queue.Advance(o, Fixtures.Now);

        Assert.Equal(OpeningStatus.Filled, next.Status);
        Assert.Equal(QueueState.Waiting, next.Queue[2].State); // nobody new is offered once filled
    }

    [Fact]
    public void Advance_ignores_non_open()
    {
        foreach (var status in new[] { OpeningStatus.Filled, OpeningStatus.Paused, OpeningStatus.Closed })
        {
            var o = OpenWith(1, QueueState.Waiting) with { Status = status };
            Assert.Same(o, Queue.Advance(o, Fixtures.Now));
        }
    }

    [Fact]
    public void Decline_moves_to_next()
    {
        var o = OpenWith(1, QueueState.Offered, QueueState.Waiting);
        o = o with { Queue = [o.Queue[0] with { RespondBy = Fixtures.Now.AddHours(1) }, o.Queue[1]] };

        var next = Queue.Respond(o, Fixtures.Id(1), accept: false, Fixtures.Now);

        Assert.Equal([QueueState.Declined, QueueState.Offered], States(next));
        Assert.Equal(Fixtures.Now, next.Queue[0].RespondedAt);
    }

    [Fact]
    public void Accept_fills_a_single_spot()
    {
        var o = OpenWith(1, QueueState.Offered, QueueState.Waiting);

        var next = Queue.Respond(o, Fixtures.Id(1), accept: true, Fixtures.Now);

        Assert.Equal(OpeningStatus.Filled, next.Status);
        Assert.Equal([QueueState.Accepted, QueueState.Waiting], States(next));
    }

    [Fact]
    public void Respond_only_touches_the_offered_entry_of_that_member()
    {
        var o = OpenWith(2, QueueState.Waiting, QueueState.Offered);
        var next = Queue.Respond(o, Fixtures.Id(1), accept: true, Fixtures.Now); // member 1 is only waiting
        Assert.Equal(QueueState.Waiting, o.Queue[0].State);
        Assert.NotEqual(QueueState.Accepted, next.Queue[0].State);
    }

    [Fact]
    public void Withdraw_offers_is_a_decline()
    {
        var o = OpenWith(1, QueueState.Offered, QueueState.Waiting);

        var expected = Queue.Respond(o, Fixtures.Id(1), false, Fixtures.Now);
        var actual = Queue.WithdrawOffers(o, Fixtures.Id(1), Fixtures.Now);

        Assert.Equal(expected.Queue, actual.Queue);
        Assert.Equal(expected.Status, actual.Status);
    }

    [Fact]
    public void Place_in_line_counts_waiting_and_offered_only()
    {
        var o = OpenWith(1, QueueState.Declined, QueueState.Offered, QueueState.Expired, QueueState.Waiting, QueueState.Accepted);

        Assert.Null(Queue.PlaceInLine(o, Fixtures.Id(1)));
        Assert.Equal(1, Queue.PlaceInLine(o, Fixtures.Id(2)));
        Assert.Null(Queue.PlaceInLine(o, Fixtures.Id(3)));
        Assert.Equal(2, Queue.PlaceInLine(o, Fixtures.Id(4)));
        Assert.Null(Queue.PlaceInLine(o, Fixtures.Id(5)));
        Assert.Null(Queue.PlaceInLine(o, Fixtures.Id(99)));
        Assert.Null(Queue.PlaceInLine(o with { Status = OpeningStatus.Filled }, Fixtures.Id(2)));
    }

    [Fact]
    public void Counts_group_declined_and_expired_as_passed()
    {
        var o = OpenWith(3, QueueState.Waiting, QueueState.Waiting, QueueState.Offered, QueueState.Accepted, QueueState.Declined, QueueState.Expired);

        Assert.Equal(new QueueCounts(2, 1, 1, 2), Queue.Counts(o));
    }
}
