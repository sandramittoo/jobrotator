using JobRotator.Api.Domain;
using JobRotator.Api.Rotation;
using JobRotator.Tests.Infrastructure;
using Xunit;

namespace JobRotator.Tests.Rotation;

/// <summary>Niches, applying and rotation roles: the rules in docs/superpowers/specs/2026-12-19-rotation-groups-design.md.</summary>
public class RotationGroupTests
{
    private static readonly DateTimeOffset Now = Fixtures.Now;
    private static readonly DateOnly Today = Fixtures.Today;

    private static Member Person(int n, Func<Member, Member>? with = null)
    {
        var member = Fixtures.Member(m => m with { Id = Fixtures.Id(n), Joined = Now.AddDays(-100 + n) });
        return with?.Invoke(member) ?? member;
    }

    /// <summary>A rotation role of 2-week stints for a group of 5, starting in a week and running for a year. The company has accepted people 1 to 20.</summary>
    private static Opening Rotation(Func<Opening, Opening>? with = null)
    {
        var opening = Fixtures.Opening(o => o with
        {
            Kind = WorkKind.Temporary,
            CoverReason = null,
            End = Today.AddDays(365),
            Rotation = new RotationPlan(5, 2),
            Decisions = [.. Enumerable.Range(1, 20).Select(n => new Decision(Fixtures.Id(n), Accepted: true, Now))],
        });
        return with?.Invoke(opening) ?? opening;
    }

    private static Member Temp(int n, Func<Member, Member>? with = null) =>
        Person(n, m => (with?.Invoke(m) ?? m) with { Kinds = [WorkKind.Temporary] });

    private static Placement Booking(DateOnly start, DateOnly? end) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Other work", "Elsewhere", start, end, Reference: false, Hired: false);

    [Fact]
    public void Someone_booked_for_later_stays_in_lines_whose_dates_do_not_overlap_their_booking()
    {
        // Booked for days 20 to 33 elsewhere, and still free before that.
        var booked = Temp(1, m => m with { LastPlaced = Now.AddDays(-30), Placements = [Booking(Today.AddDays(20), Today.AddDays(33))] });
        var free = Temp(2, m => m with { LastPlaced = Now.AddDays(-10) });
        var oneOff = (int start, int days) => Fixtures.Opening(o => o with
        {
            Kind = WorkKind.Temporary, CoverReason = null, Start = Today.AddDays(start), End = Today.AddDays(start + days - 1),
        });

        // Days 1 to 3: no clash, and they have waited longest, so they are first.
        Assert.Equal([booked.Id, free.Id], Queue.Build(oneOff(1, 3), [booked, free], Now).Select(e => e.MemberId));
        // Days 25 to 27 fall inside the booking: left out.
        Assert.Equal([free.Id], Queue.Build(oneOff(25, 3), [booked, free], Now).Select(e => e.MemberId));
        // A role with no end date clashes with any later booking.
        var open = Fixtures.Opening(o => o with { Kind = WorkKind.Temporary, CoverReason = null, Start = Today.AddDays(1), End = null });
        Assert.Equal([free.Id], Queue.Build(open, [booked, free], Now).Select(e => e.MemberId));
        // A placement that ended before the work starts is no clash.
        var past = Temp(3, m => m with { Placements = [Booking(Today.AddDays(-20), Today.AddDays(-5))] });
        Assert.Contains(past.Id, Queue.Build(oneOff(1, 3), [past], Now).Select(e => e.MemberId));
    }

    [Fact]
    public void A_rotation_line_leaves_out_someone_booked_during_the_next_stint_until_it_no_longer_clashes()
    {
        // The role starts in a week: the next stint is days 7 to 20.
        var booked = Temp(1, m => m with { Placements = [Booking(Today.AddDays(10), Today.AddDays(12))] });
        var free = Temp(2);
        Assert.Equal([free.Id], Queue.Build(Rotation(), [booked, free], Now).Select(e => e.MemberId));

        // Once the first stint is booked, the next one is days 21 to 34: no clash, so they are back in line.
        var first = Fixtures.QueueEntry(free.Id, e => e with
        {
            State = QueueState.Accepted, RespondedAt = Now, StintStart = Today.AddDays(7), StintEnd = Today.AddDays(20),
        });
        var line = Queue.Build(Rotation(o => o with { Queue = [first] }), [booked, free], Now);
        Assert.Contains(line, e => e.MemberId == booked.Id && e.State == QueueState.Waiting);
    }

    [Theory]
    [InlineData(new int[0], 7, 20)] // Nobody booked: from the first day.
    [InlineData(new[] { 7, 20 }, 21, 34)] // After the one booked.
    [InlineData(new[] { 21, 34 }, 7, 20)] // The first stint was given up: its two weeks are free again.
    [InlineData(new[] { 17, 30 }, 7, 16)] // Ten free days before the next one: a shorter stint fills them.
    [InlineData(new[] { 13, 26 }, 27, 40)] // Six days are too few to call someone in for.
    [InlineData(new[] { 7, 9, 21, 34 }, 10, 20)] // Someone left on day 9 with the next booked from day 21.
    public void The_next_stint_fills_a_gap_of_a_week_or_more(int[] booked, int from, int to)
    {
        var stints = booked.Chunk(2).Select(b => (Today.AddDays(b[0]), Today.AddDays(b[1])));

        Assert.Equal((Today.AddDays(from), Today.AddDays(to)), Queue.NextStint(Today.AddDays(7), Today.AddDays(180), 2, stints, Today));
    }

    private static Opening Run(Opening opening, IReadOnlyList<Member> members, DateTimeOffset now)
    {
        var round = Queue.EndStints(opening, now);
        return Queue.Advance(round with { Queue = Queue.Build(round, members, now) }, now);
    }

    [Theory]
    [InlineData("Pastry chef", "Pastry", true)]
    [InlineData("Line Cook", "Line cook", true)]
    [InlineData("Cook", "Line cook", true)]
    [InlineData("Dishwasher", "Pastry", false)]
    [InlineData("IT", "IT support", false)]
    public void Niches_match_loosely_so_old_free_text_titles_still_count(string title, string niche, bool matches) =>
        Assert.Equal(matches, Niches.Matches(title, niche));

    [Fact]
    public void A_role_with_a_niche_only_matches_that_niche_and_open_to_anyone_matches_everyone()
    {
        var cook = Fixtures.Member();
        var tech = Fixtures.Member(m => m with { Skills = [new Skill(Category.Tech, "Help desk", 2)] });

        Assert.Equal(0, Eligibility.MatchTier(cook, Fixtures.Opening(o => o with { Niche = "Line cook" })));
        Assert.Null(Eligibility.MatchTier(cook, Fixtures.Opening(o => o with { Niche = "Pastry" })));
        Assert.Equal(0, Eligibility.MatchTier(tech, Fixtures.Opening(o => o with { OpenToAnyone = true })));
        Assert.True(Eligibility.IsEligible(tech, Fixtures.Opening(o => o with { OpenToAnyone = true })));
    }

    [Fact]
    public void Applying_opens_a_role_outside_the_niche_but_not_its_hard_requirements()
    {
        var cook = Fixtures.Member(m => m with { Kinds = [WorkKind.Temporary] });
        var pastry = Fixtures.Opening(o => o with { Niche = "Pastry" });

        Assert.False(Eligibility.IsEligible(cook, pastry));
        Assert.True(Eligibility.CanApply(cook, pastry));
        // Applying also stands in for the kinds of work they chose (cover here).
        Assert.True(Eligibility.IsEligible(cook, pastry with { Applicants = [new Application(cook.Id, Now)] }));
        Assert.False(Eligibility.CanApply(cook, pastry with { Applicants = [new Application(cook.Id, Now)] }));

        var farAway = cook with { Location = Location.Ottawa };
        Assert.False(Eligibility.CanApply(farAway, pastry));
        var certified = pastry with { RequiredCredentials = ["Food handler"] };
        Assert.False(Eligibility.CanApply(cook, certified));
        // Someone who already matches is in the line without applying.
        Assert.False(Eligibility.CanApply(Fixtures.Member(), Fixtures.Opening()));
    }

    [Fact]
    public void Someone_on_a_placement_can_apply_and_joins_the_line_once_free()
    {
        var placed = Fixtures.Member(m => m with { Status = MemberStatus.Placed });
        var pastry = Fixtures.Opening(o => o with { Niche = "Pastry" });
        Assert.True(Eligibility.CanApply(placed, pastry));
    }

    [Fact]
    public void A_rotation_line_goes_by_longest_wait_not_by_skill_or_city()
    {
        var secondSkill = Temp(1, m => m with
        {
            Skills = [new Skill(Category.Tech, "Help desk", 1), new Skill(Category.Culinary, "Line cook", 1)],
            Location = Location.Ottawa,
            AnyLocation = true,
            LastPlaced = Now.AddDays(-200),
        });
        var primary = Temp(2, m => m with { LastPlaced = Now.AddDays(-10) });
        var neverPlaced = Temp(3);

        var line = Queue.Build(Rotation(), [primary, neverPlaced, secondSkill], Now);

        // Joined 97 days ago beats placed 10 days ago; placed 200 days ago beats both.
        Assert.Equal([secondSkill.Id, neverPlaced.Id, primary.Id], line.Select(e => e.MemberId));
    }

    [Fact]
    public void An_earlier_application_breaks_a_tie_in_waiting_time()
    {
        var joined = Now.AddDays(-50);
        var a = Temp(1, m => m with { Joined = joined });
        var b = Temp(2, m => m with { Joined = joined });
        var opening = Rotation(o => o with { Applicants = [new Application(b.Id, Now.AddDays(-60)), new Application(a.Id, Now.AddDays(-5))] });

        Assert.Equal([b.Id, a.Id], Queue.Build(opening, [a, b], Now).Select(e => e.MemberId));
    }

    [Fact]
    public void Stints_are_offered_one_at_a_time_and_booked_back_to_back_two_ahead()
    {
        var people = Enumerable.Range(1, 6).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);

        Assert.Equal(1, opening.Queue.Count(e => e.State == QueueState.Offered));
        var first = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;

        opening = Queue.Respond(opening, first, accept: true, Now);
        var booked = opening.Queue.Single(e => e.MemberId == first);
        Assert.Equal((Today.AddDays(7), Today.AddDays(20)), (booked.StintStart!.Value, booked.StintEnd!.Value));
        Assert.Equal(OpeningStatus.Open, opening.Status);

        var second = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;
        opening = Queue.Respond(opening, second, accept: true, Now);
        var next = opening.Queue.Single(e => e.MemberId == second);
        Assert.Equal(Today.AddDays(21), next.StintStart);
        Assert.Equal(Today.AddDays(34), next.StintEnd);

        // Two booked: nobody else is offered until the first stint is over.
        Assert.DoesNotContain(opening.Queue, e => e.State == QueueState.Offered);
        Assert.Equal(OpeningStatus.Open, opening.Status);
    }

    [Fact]
    public void The_last_stint_is_cut_short_by_the_role_end_and_none_starts_after_it()
    {
        var opening = Rotation(o => o with { End = Today.AddDays(10) });
        var people = Enumerable.Range(1, 3).Select(n => Temp(n)).ToList();
        opening = Run(opening, people, Now);
        var first = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;

        opening = Queue.Respond(opening, first, accept: true, Now);

        Assert.Equal(Today.AddDays(10), opening.Queue.Single(e => e.MemberId == first).StintEnd);
        Assert.DoesNotContain(opening.Queue, e => e.State == QueueState.Offered);
    }

    [Fact]
    public void When_a_stint_ends_a_new_round_starts_and_the_people_who_said_no_get_another_turn()
    {
        var people = Enumerable.Range(1, 4).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);
        var no = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;
        opening = Queue.Respond(opening, no, accept: false, Now);
        var worker = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;
        opening = Queue.Respond(opening, worker, accept: true, Now);
        var stintEnd = opening.Queue.Single(e => e.MemberId == worker).StintEnd!.Value;

        // The day after the stint: the worker is free again (they waited least, having just worked).
        var after = Now.AddDays(stintEnd.DayNumber - Today.DayNumber + 1);
        var free = people.Select(p => p.Id == worker ? p with { LastPlaced = Now } : p).ToList();
        opening = Run(opening, free, after);

        Assert.DoesNotContain(opening.Queue, e => e.State is QueueState.Declined);
        Assert.Contains(opening.Queue, e => e.MemberId == no && e.State is QueueState.Waiting or QueueState.Offered);
        Assert.Equal(worker, opening.Queue.Last().MemberId);
    }

    [Fact]
    public void The_group_is_the_booked_stints_then_the_offer_then_the_line_up_to_its_size()
    {
        var people = Enumerable.Range(1, 8).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);
        var first = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;
        opening = Queue.Respond(opening, first, accept: true, Now);

        var group = Queue.Group(opening, Now);

        Assert.Equal(5, group.Count);
        Assert.Equal(first, group[0].MemberId);
        Assert.Equal(QueueState.Offered, group[1].State);
        Assert.Empty(Queue.Group(Fixtures.Opening(), Now));
    }

    [Fact]
    public void Passing_skips_the_person_holding_the_offer_and_offers_the_next()
    {
        var people = Enumerable.Range(1, 3).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);
        var next = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;

        var (after, skipped) = Queue.Skip(opening, Now);

        Assert.Equal(next, skipped);
        Assert.Equal(QueueState.Skipped, after.Queue.Single(e => e.MemberId == next).State);
        Assert.NotEqual(next, after.Queue.Single(e => e.State == QueueState.Offered).MemberId);
        Assert.Equal(1, Queue.Counts(after).Passed);
        Assert.Null(Queue.Skip(opening with { Queue = [] }, Now).Skipped);
    }

    private static Opening Undecided() => Rotation(o => o with { Decisions = [] });

    [Fact]
    public void Nobody_is_offered_a_rotation_role_until_the_company_accepts_them()
    {
        var people = Enumerable.Range(1, 3).Select(n => Temp(n)).ToList();
        var opening = Run(Undecided(), people, Now);

        Assert.All(opening.Queue, e => Assert.Equal(QueueState.Waiting, e.State));
        Assert.Equal(new QueueCounts(3, 0, 0, 0, ToReview: 3), Queue.Counts(opening));
        Assert.Empty(Queue.Group(opening, Now));
        Assert.Null(Queue.PlaceInLine(opening, people[0].Id));
        // They can still see where they stand among everyone who fits.
        Assert.Equal((3, 3), Queue.Standing(opening, people[2].Id));
        Assert.Null(Queue.Skip(opening, Now).Skipped);

        // The second and third are accepted: the third has waited less, so the offer goes to the second.
        opening = Queue.Decide(opening with { Status = OpeningStatus.Paused }, people[2].Id, accept: true, Now) with { Status = OpeningStatus.Open };
        opening = Queue.Decide(opening, people[1].Id, accept: true, Now);
        Assert.Equal(people[1].Id, opening.Queue.Single(e => e.State == QueueState.Offered).MemberId);
        Assert.Equal([people[1].Id, people[2].Id], Queue.Group(opening, Now).Select(e => e.MemberId));
        Assert.Equal(2, Queue.PlaceInLine(opening, people[2].Id));
        Assert.Equal((2, 2), Queue.Standing(opening, people[2].Id));
        Assert.Equal((1, 3), Queue.Standing(opening, people[0].Id));
        Assert.Equal(1, Queue.Counts(opening).ToReview);
    }

    [Fact]
    public void Turning_someone_down_takes_their_offer_and_keeps_them_out_of_later_rounds()
    {
        var people = Enumerable.Range(1, 3).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);
        Assert.Equal(people[0].Id, opening.Queue.Single(e => e.State == QueueState.Offered).MemberId);

        opening = Queue.Decide(opening, people[0].Id, accept: false, Now);
        Assert.Equal(QueueState.Skipped, opening.Queue.Single(e => e.MemberId == people[0].Id).State);
        Assert.Equal(people[1].Id, opening.Queue.Single(e => e.State == QueueState.Offered).MemberId);

        // A stint is worked and a new round starts: they are still out, and still listed so the company can change its mind.
        opening = Queue.Respond(opening, people[1].Id, accept: true, Now);
        opening = Run(opening, people, Now.AddDays(21));
        Assert.Equal(QueueState.Skipped, opening.Queue.Single(e => e.MemberId == people[0].Id).State);

        opening = Queue.Decide(opening, people[0].Id, accept: true, Now.AddDays(21));
        Assert.Contains(opening.Queue, e => e.MemberId == people[0].Id && e.State is QueueState.Waiting or QueueState.Offered);
        Assert.Single(opening.Decisions, d => d.MemberId == people[0].Id);
    }

    [Fact]
    public void Being_accepted_lasts_across_rounds()
    {
        var people = Enumerable.Range(1, 2).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(), people, Now);
        opening = Queue.Respond(opening, people[0].Id, accept: true, Now);
        opening = Run(opening, people, Now.AddDays(21));

        // Back in the next round and offered it straight away, with no second decision needed.
        Assert.Equal(QueueState.Offered, opening.Queue.Single(e => e.MemberId == people[0].Id).State);
        Assert.Equal(0, Queue.Counts(opening).ToReview);
    }

    [Fact]
    public void A_name_shows_for_a_rotation_group_an_offer_or_an_application_and_otherwise_stays_hidden()
    {
        var waiting = Fixtures.QueueEntry(Fixtures.Id(1), e => e with { State = QueueState.Waiting, OfferedAt = null });
        var offered = waiting with { State = QueueState.Offered, OfferedAt = Now };
        var oneOff = Fixtures.Opening();

        Assert.False(Queue.NameShown(oneOff, waiting));
        Assert.True(Queue.NameShown(oneOff, offered));
        Assert.True(Queue.NameShown(oneOff with { Applicants = [new Application(Fixtures.Id(1), Now)] }, waiting));
        Assert.True(Queue.NameShown(Undecided(), waiting));

        // Once the role is over, only the resumes of people who took it can be opened.
        Assert.True(Queue.ResumeShown(oneOff, offered));
        Assert.False(Queue.ResumeShown(oneOff with { Status = OpeningStatus.Filled }, offered with { State = QueueState.Declined }));
        Assert.True(Queue.ResumeShown(oneOff with { Status = OpeningStatus.Filled }, offered with { State = QueueState.Accepted }));
    }

    [Fact]
    public void The_answer_window_for_a_stint_counts_from_the_stint_not_the_role_start()
    {
        var people = Enumerable.Range(1, 3).Select(n => Temp(n)).ToList();
        var opening = Run(Rotation(o => o with { Start = Today }), people, Now);
        var first = opening.Queue.Single(e => e.State == QueueState.Offered).MemberId;
        opening = Queue.Respond(opening, first, accept: true, Now);

        // The next stint starts in two weeks, so its offer gets the full two days.
        var offer = opening.Queue.Single(e => e.State == QueueState.Offered);
        Assert.Equal(Now.AddHours(48), offer.RespondBy);
    }
}
