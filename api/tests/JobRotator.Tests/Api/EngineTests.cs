using JobRotator.Api.Data;
using JobRotator.Api.Data.Entities;
using JobRotator.Api.Domain;
using JobRotator.Api.Engine;
using JobRotator.Api.Rotation;
using JobRotator.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using Xunit;

namespace JobRotator.Tests.Api;

[Collection(PostgresFixture.Collection)]
public sealed class EngineTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly Guid EmployerId = Fixtures.Id(200);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _clock = new(Fixtures.Now);
    private readonly List<AppDbContext> _contexts = [];
    private NpgsqlDataSource _dataSource = null!;

    public async ValueTask InitializeAsync()
    {
        await postgres.ResetAsync();
        _dataSource = DbSetup.CreateDataSource(postgres.DatabaseUrl);
        await using var db = NewDb();
        db.Employers.Add(new EmployerEntity
        {
            Id = EmployerId,
            Name = "Northpoint Kitchen",
            Contact = "Bo Boss",
            Email = "boss@example.test",
            Location = Location.Toronto,
            Joined = Fixtures.Now.AddDays(-60),
        });
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var db in _contexts) await db.DisposeAsync();
        await _dataSource.DisposeAsync();
    }

    /// <summary>Each context has its own connection from the pool, so two engines are two sessions.</summary>
    private AppDbContext NewDb()
    {
        var db = new AppDbContext(DbSetup.Options(_dataSource).Options);
        _contexts.Add(db);
        return db;
    }

    private RotationEngine NewEngine() => new(NewDb(), _clock);

    /// <summary>An eligible line cook; a lower <paramref name="n"/> joined earlier, so stands earlier in line.</summary>
    private async Task SeedMembers(params int[] ns)
    {
        await using var db = NewDb();
        foreach (var n in ns)
        {
            db.Members.Add(new MemberEntity
            {
                // Finished joining: signed, with a confirmed number of their own.
                AgreementVersion = SampleAgreement.Version,
                AgreementName = "Test Member",
                AgreementSignedAt = Fixtures.Now,
                PhoneE164 = TestJoining.NextE164(),
                PhoneVerifiedAt = Fixtures.Now,
                Id = Fixtures.Id(n),
                Name = $"Member{n} Test",
                Email = $"m{n}@example.test",
                Location = Location.Toronto,
                Kinds = [WorkKind.Cover],
                Hours = Hours.Either,
                AvailableFrom = Fixtures.Today,
                Plan = MembershipId.Standard,
                Status = MemberStatus.Available,
                Joined = Fixtures.Now.AddDays(-50 + n),
                Skills = [new MemberSkillEntity { Rank = 0, Field = Category.Culinary, Title = "Line cook", Years = 3 }],
            });
        }
        await db.SaveChangesAsync(Ct);
    }

    private static NewOpening Input(string title = "Line cook cover", int spots = 1) => new(
        EmployerId: EmployerId,
        Title: title,
        Field: Category.Culinary,
        Kind: WorkKind.Cover,
        CoverReason: CoverReason.SickDay,
        Location: Location.Toronto,
        Workplace: Workplace.OnSite,
        Hours: OpeningHours.Full,
        Start: Fixtures.Today.AddDays(7),
        End: Fixtures.Today.AddDays(8),
        Pay: new Pay(2000, PayPeriod.Hour),
        Summary: "Cover a sick day.",
        Requirements: [],
        RequiredCredentials: [],
        Spots: spots);

    private async Task<Guid> Post(string title = "Line cook cover", int spots = 1) =>
        (await NewEngine().PostOpeningAsync(Input(title, spots), Origin.Posted, Ct)).Opening.Id;

    private async Task<List<QueueEntryEntity>> Line(Guid openingId)
    {
        await using var db = NewDb();
        return await db.QueueEntries.AsNoTracking().Where(e => e.OpeningId == openingId).OrderBy(e => e.Position).ToListAsync(Ct);
    }

    private async Task<QueueState> StateOf(Guid openingId, int member) =>
        (await Line(openingId)).Single(e => e.MemberId == Fixtures.Id(member)).State;

    [Fact]
    public async Task Posting_offers_first_in_line()
    {
        await SeedMembers(3, 1, 2);

        var (opening, offers) = await NewEngine().PostOpeningAsync(Input(), Origin.Posted, Ct);

        var offer = Assert.Single(offers);
        Assert.Equal(Fixtures.Id(1), offer.MemberId);
        Assert.Equal(opening.Id, offer.OpeningId);
        Assert.Equal(Fixtures.Now.AddHours(Queue.OfferHours), offer.RespondBy);
        Assert.Equal(OpeningStatus.Open, opening.Status);
        Assert.Equal(Origin.Posted, opening.Origin);

        var line = await Line(opening.Id);
        Assert.Equal([Fixtures.Id(1), Fixtures.Id(2), Fixtures.Id(3)], line.Select(e => e.MemberId));
        Assert.Equal([0, 1, 2], line.Select(e => e.Position));
        Assert.Equal([QueueState.Offered, QueueState.Waiting, QueueState.Waiting], line.Select(e => e.State));
    }

    [Fact]
    public async Task Accept_places_member_and_withdraws_other_offers()
    {
        await SeedMembers(1, 2);
        var a = await Post("Line cook A");
        var b = await Post("Line cook B");
        Assert.Equal(QueueState.Offered, await StateOf(b, 1));

        var offers = await NewEngine().RespondToOfferAsync(a, Fixtures.Id(1), accept: true, Ct);

        var offer = Assert.Single(offers, o => o.Kind == NoticeKind.Offer);
        Assert.Equal((Fixtures.Id(2), b), (offer.MemberId, offer.OpeningId));
        Assert.Equal((Fixtures.Id(1), a), Assert.Single(offers, o => o.Kind == NoticeKind.Booked) is var yes ? (yes.MemberId, yes.OpeningId) : default);
        Assert.Equal(2, offers.Count);
        Assert.Equal(QueueState.Accepted, await StateOf(a, 1));
        Assert.Equal(QueueState.Declined, await StateOf(b, 1));
        Assert.Equal(QueueState.Offered, await StateOf(b, 2));

        await using var db = NewDb();
        var member = await db.Members.AsNoTracking().Include(m => m.Placements).SingleAsync(m => m.Id == Fixtures.Id(1), Ct);
        // The work starts in a week: busy only from then (the worker marks them placed on the day). B's offer was
        // taken back because its dates overlap.
        Assert.Equal(MemberStatus.Available, member.Status);
        Assert.Equal(Fixtures.Now, member.LastPlaced);
        var placement = Assert.Single(member.Placements);
        Assert.Equal(a, placement.OpeningId);
        Assert.Equal("Line cook A", placement.Title);
        Assert.Equal("Northpoint Kitchen", placement.EmployerName);
        Assert.Equal(Fixtures.Today.AddDays(7), placement.Start);
        Assert.Equal(Fixtures.Today.AddDays(8), placement.End);
        Assert.False(placement.Hired);
        Assert.Equal(OpeningStatus.Filled, (await db.Openings.AsNoTracking().SingleAsync(o => o.Id == a, Ct)).Status);
    }

    [Fact]
    public async Task Two_accepts_on_last_spot_one_wins()
    {
        await SeedMembers(1, 2);
        var opening = Fixtures.Id(100);
        await using (var connection = await _dataSource.OpenConnectionAsync(Ct))
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO openings (id, employer_id, title, field, kind, location, workplace, hours, start, summary,
                    requirements, required_credentials, spots, status, posted, origin, pay_amount, pay_period)
                VALUES (@o, @e, 'Line cook cover', 'Culinary', 'cover', 'Toronto', 'On-site', 'full', @start, '',
                    '{}', '{}', 1, 'open', @now, 'posted', 2000, 'hour');
                INSERT INTO queue_entries (opening_id, member_id, tier, same_city, state, offered_at, respond_by, position)
                VALUES (@o, @m1, 0, true, 'offered', @now, @by, 0), (@o, @m2, 0, true, 'offered', @now, @by, 1);
                """;
            cmd.Parameters.AddWithValue("o", opening);
            cmd.Parameters.AddWithValue("e", EmployerId);
            cmd.Parameters.AddWithValue("m1", Fixtures.Id(1));
            cmd.Parameters.AddWithValue("m2", Fixtures.Id(2));
            cmd.Parameters.AddWithValue("start", Fixtures.Today.AddDays(7));
            cmd.Parameters.AddWithValue("now", Fixtures.Now);
            cmd.Parameters.AddWithValue("by", Fixtures.Now.AddHours(24));
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        var first = NewEngine();
        var second = NewEngine();
        var results = await Task.WhenAll(
            Attempt(() => first.RespondToOfferAsync(opening, Fixtures.Id(1), accept: true, Ct)),
            Attempt(() => second.RespondToOfferAsync(opening, Fixtures.Id(2), accept: true, Ct)));

        Assert.Single(results, r => r is null);
        var loser = Assert.Single(results, r => r is not null);
        Assert.Contains(loser!.Error, new[] { EngineError.NotOffered, EngineError.AlreadyAnswered });

        Assert.Single(await Line(opening), e => e.State == QueueState.Accepted);
        await using var db = NewDb();
        Assert.Equal(1, await db.Placements.CountAsync(Ct));
        // The work starts in a week, so nobody is placed yet.
        Assert.Equal(0, await db.Members.CountAsync(m => m.Status == MemberStatus.Placed, Ct));

        static async Task<EngineException?> Attempt(Func<Task> action)
        {
            await Task.Yield();
            try { await action(); return null; }
            catch (EngineException e) { return e; }
        }
    }

    /// <summary>
    /// Posting builds a line that includes member 1 (its queue_entries insert takes an FK share lock on the
    /// member row) while member 1, holding their own member lock, accepts elsewhere or pauses. Neither may deadlock.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Posting_while_a_member_accepts_or_pauses_does_not_deadlock(bool accept)
    {
        await SeedMembers(1, 2);
        var a = await Post("Line cook A");
        Assert.Equal(QueueState.Offered, await StateOf(a, 1));

        var poster = NewEngine();
        var member = NewEngine();
        var results = await Task.WhenAll(
            Attempt(async () => await poster.PostOpeningAsync(Input("Line cook B"), Origin.Posted, Ct)),
            Attempt(() => accept
                ? member.RespondToOfferAsync(a, Fixtures.Id(1), accept: true, Ct)
                : member.SetMemberStatusAsync(Fixtures.Id(1), MemberStatus.Paused, Ct)));

        Assert.All(results, r => Assert.Null(r));
        await using var db = NewDb();
        var b = (await db.Openings.AsNoTracking().SingleAsync(o => o.Title == "Line cook B", Ct)).Id;
        var m1 = await db.Members.AsNoTracking().SingleAsync(m => m.Id == Fixtures.Id(1), Ct);
        // A yes books work that starts in a week, so they stay available until then; B overlaps it, so no offer.
        Assert.Equal(accept ? MemberStatus.Available : MemberStatus.Paused, m1.Status);
        Assert.DoesNotContain(await Line(b), e => e.MemberId == Fixtures.Id(1) && e.State == QueueState.Offered);
        Assert.Equal(QueueState.Offered, await StateOf(b, 2));
        Assert.Empty(await NewEngine().RerunAsync(Ct));

        static async Task<Exception?> Attempt(Func<Task> action)
        {
            await Task.Yield();
            try { await action(); return null; }
            catch (Exception e) { return e; }
        }
    }

    [Fact]
    public async Task Tick_frees_members_whose_placement_ended()
    {
        await SeedMembers(1, 2);
        var today = BusinessClock.Today(Fixtures.Now);
        await using (var db = NewDb())
        {
            foreach (var (n, end) in new[] { (1, today.AddDays(-1)), (2, today) })
            {
                var m = await db.Members.SingleAsync(x => x.Id == Fixtures.Id(n), Ct);
                m.Status = MemberStatus.Placed;
                m.Placements.Add(new PlacementEntity { Id = Fixtures.Id(500 + n), Title = "Old job", EmployerName = "Old", Start = today.AddDays(-5), End = end });
            }
            await db.SaveChangesAsync(Ct);
        }
        var opening = await Post();
        Assert.Empty(await Line(opening));

        var report = await NewEngine().TickAsync(Ct);

        Assert.Equal(1, report.Freed);
        Assert.Equal(0, report.Expired);
        var offer = Assert.Single(report.Offers);
        Assert.Equal((Fixtures.Id(1), opening), (offer.MemberId, offer.OpeningId));
        await using var check = NewDb();
        var statuses = await check.Members.AsNoTracking().OrderBy(m => m.Id).Select(m => m.Status).ToListAsync(Ct);
        Assert.Equal([MemberStatus.Available, MemberStatus.Placed], statuses);
    }

    [Fact]
    public async Task Tick_expires_unanswered_offers_and_moves_on()
    {
        await SeedMembers(1, 2);
        var opening = await Post();

        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));
        var report = await NewEngine().TickAsync(Ct);

        Assert.Equal(1, report.Expired);
        Assert.Equal(0, report.Freed);
        Assert.Equal(Fixtures.Id(2), Assert.Single(report.Offers).MemberId);
        Assert.Equal(QueueState.Expired, await StateOf(opening, 1));
    }

    [Fact]
    public async Task Pausing_opening_returns_offers_to_waiting()
    {
        await SeedMembers(1, 2);
        var opening = await Post();

        var paused = await NewEngine().SetOpeningStatusAsync(opening, OpeningStatus.Paused, Ct);

        Assert.Empty(paused);
        var line = await Line(opening);
        Assert.All(line, e => Assert.Equal(QueueState.Waiting, e.State));
        Assert.All(line, e => Assert.Null(e.OfferedAt));
        Assert.All(line, e => Assert.Null(e.RespondBy));

        var reopened = await NewEngine().SetOpeningStatusAsync(opening, OpeningStatus.Open, Ct);
        Assert.Equal(Fixtures.Id(1), Assert.Single(reopened).MemberId);
    }

    [Fact]
    public async Task Answering_after_respond_by_expires_the_offer_and_moves_on()
    {
        await SeedMembers(1, 2);
        var opening = await Post();
        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));

        var error = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToOfferAsync(opening, Fixtures.Id(1), accept: true, Ct));

        Assert.Equal(EngineError.OfferEnded, error.Error);
        Assert.Equal(QueueState.Expired, await StateOf(opening, 1));
        Assert.Equal(QueueState.Offered, await StateOf(opening, 2));
        await using var db = NewDb();
        Assert.Equal(MemberStatus.Available, (await db.Members.AsNoTracking().SingleAsync(m => m.Id == Fixtures.Id(1), Ct)).Status);
    }

    [Fact]
    public async Task Answering_twice_or_without_an_offer_is_refused()
    {
        await SeedMembers(1, 2);
        var opening = await Post();

        var notOffered = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToOfferAsync(opening, Fixtures.Id(2), accept: true, Ct));
        Assert.Equal(EngineError.NotOffered, notOffered.Error);

        await NewEngine().RespondToOfferAsync(opening, Fixtures.Id(1), accept: false, Ct);
        var again = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToOfferAsync(opening, Fixtures.Id(1), accept: true, Ct));
        Assert.Equal(EngineError.AlreadyAnswered, again.Error);

        var missing = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToOfferAsync(Fixtures.Id(999), Fixtures.Id(1), accept: true, Ct));
        Assert.Equal(EngineError.NotFound, missing.Error);
    }

    [Fact]
    public async Task Pausing_a_member_passes_their_offers_on_at_once()
    {
        await SeedMembers(1, 2);
        var opening = await Post();

        var offers = await NewEngine().SetMemberStatusAsync(Fixtures.Id(1), MemberStatus.Paused, Ct);

        Assert.Equal(Fixtures.Id(2), Assert.Single(offers).MemberId);
        Assert.Equal(QueueState.Declined, await StateOf(opening, 1));
    }

    [Fact]
    public async Task Accepting_a_buyout_hires_the_member_and_passes_their_offers_on()
    {
        await SeedMembers(1, 2);
        var opening = await Post();
        var buyoutId = Fixtures.Id(700);
        await using (var db = NewDb())
        {
            db.Buyouts.Add(new BuyoutEntity
            {
                Id = buyoutId,
                MemberId = Fixtures.Id(1),
                EmployerId = EmployerId,
                Role = "Sous chef",
                AmountCents = 150000,
                Status = BuyoutStatus.Offered,
                CreatedAt = Fixtures.Now,
            });
            await db.SaveChangesAsync(Ct);
        }

        var stranger = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToBuyoutAsync(buyoutId, Fixtures.Id(2), accept: true, Ct));
        Assert.Equal(EngineError.NotFound, stranger.Error);

        var offers = await NewEngine().RespondToBuyoutAsync(buyoutId, Fixtures.Id(1), accept: true, Ct);

        Assert.Equal(Fixtures.Id(2), Assert.Single(offers).MemberId);
        Assert.Equal(QueueState.Declined, await StateOf(opening, 1));
        await using (var db = NewDb())
        {
            var member = await db.Members.AsNoTracking().Include(m => m.Placements).SingleAsync(m => m.Id == Fixtures.Id(1), Ct);
            Assert.Equal(MemberStatus.Hired, member.Status);
            var placement = Assert.Single(member.Placements);
            Assert.True(placement.Hired);
            Assert.Equal("Sous chef", placement.Title);
            Assert.Equal("Northpoint Kitchen", placement.EmployerName);
            Assert.Equal(BusinessClock.Today(Fixtures.Now), placement.Start);
            Assert.Null(placement.End);
            var buyout = await db.Buyouts.AsNoTracking().SingleAsync(b => b.Id == buyoutId, Ct);
            Assert.Equal((BuyoutStatus.Accepted, (DateTimeOffset?)Fixtures.Now), (buyout.Status, buyout.RespondedAt));
        }

        var again = await Assert.ThrowsAsync<EngineException>(() => NewEngine().RespondToBuyoutAsync(buyoutId, Fixtures.Id(1), accept: false, Ct));
        Assert.Equal(EngineError.AlreadyAnswered, again.Error);
    }

    private static readonly Guid OtherEmployerId = Fixtures.Id(201);

    /// <summary>A second employer with the same name as the first, and a filled opening for each, placing member 1 at both.</summary>
    private async Task<(Guid MineOpening, Guid TheirOpening, Guid Mine, Guid Theirs)> SeedTwinEmployersAsync(bool placeAtMine = true)
    {
        await SeedMembers(1);
        await using var db = NewDb();
        db.Employers.Add(new EmployerEntity
        {
            Id = OtherEmployerId,
            Name = "Northpoint Kitchen",
            Contact = "Other Boss",
            Email = "other@example.test",
            Location = Location.Toronto,
            Joined = Fixtures.Now.AddDays(-60),
        });
        OpeningEntity Filled(Guid id, Guid employer) => new()
        {
            Id = id,
            EmployerId = employer,
            Title = "Line cook cover",
            Field = Category.Culinary,
            Kind = WorkKind.Cover,
            Location = Location.Toronto,
            Workplace = Workplace.OnSite,
            Hours = OpeningHours.Full,
            Start = Fixtures.Today.AddDays(-30),
            Spots = 1,
            Status = OpeningStatus.Filled,
            Posted = Fixtures.Now.AddDays(-40),
            Origin = Origin.Posted,
        };
        var (mineOpening, theirOpening) = (Fixtures.Id(110), Fixtures.Id(111));
        db.Openings.AddRange(Filled(mineOpening, EmployerId), Filled(theirOpening, OtherEmployerId));
        await db.SaveChangesAsync(Ct);

        var (mine, theirs) = (Fixtures.Id(910), Fixtures.Id(911));
        PlacementEntity Placement(Guid id, Guid opening, int daysAgo) => new()
        {
            Id = id,
            MemberId = Fixtures.Id(1),
            OpeningId = opening,
            Title = "Line cook cover",
            EmployerName = "Northpoint Kitchen",
            Start = Fixtures.Today.AddDays(-daysAgo),
            End = Fixtures.Today.AddDays(-daysAgo + 3),
        };
        if (placeAtMine) db.Placements.Add(Placement(mine, mineOpening, 30));
        db.Placements.Add(Placement(theirs, theirOpening, 10));
        await db.SaveChangesAsync(Ct);
        return (mineOpening, theirOpening, mine, theirs);
    }

    private async Task<Guid> SeedBuyoutAsync(Guid? openingId, Guid? employerId = null)
    {
        var id = Guid.NewGuid();
        await using var db = NewDb();
        db.Buyouts.Add(new BuyoutEntity
        {
            Id = id,
            MemberId = Fixtures.Id(1),
            EmployerId = employerId ?? EmployerId,
            OpeningId = openingId,
            Role = "Sous chef",
            AmountCents = 150000,
            Status = BuyoutStatus.Offered,
            CreatedAt = Fixtures.Now,
        });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    private async Task<Dictionary<Guid, bool>> HiredFlagsAsync()
    {
        await using var db = NewDb();
        return await db.Placements.AsNoTracking().Where(p => p.MemberId == Fixtures.Id(1)).ToDictionaryAsync(p => p.Id, p => p.Hired, Ct);
    }

    [Fact]
    public async Task Buyout_hires_the_placement_at_its_own_opening_not_a_same_named_employers()
    {
        var (mineOpening, _, mine, theirs) = await SeedTwinEmployersAsync();
        var buyout = await SeedBuyoutAsync(mineOpening);

        await NewEngine().RespondToBuyoutAsync(buyout, Fixtures.Id(1), accept: true, Ct);

        // Their placement is the later one, so the old last-placement-by-name rule would have hired it instead.
        var flags = await HiredFlagsAsync();
        Assert.Equal(2, flags.Count);
        Assert.True(flags[mine]);
        Assert.False(flags[theirs]);
    }

    [Fact]
    public async Task Buyout_without_an_opening_matches_placements_by_employer_not_name()
    {
        var (_, _, mine, theirs) = await SeedTwinEmployersAsync();
        var buyout = await SeedBuyoutAsync(openingId: null);

        await NewEngine().RespondToBuyoutAsync(buyout, Fixtures.Id(1), accept: true, Ct);

        var flags = await HiredFlagsAsync();
        Assert.True(flags[mine]);
        Assert.False(flags[theirs]);
    }

    [Fact]
    public async Task Buyout_from_an_employer_with_no_placement_adds_one_and_leaves_a_same_named_employers_alone()
    {
        var (_, _, _, theirs) = await SeedTwinEmployersAsync(placeAtMine: false);
        var buyout = await SeedBuyoutAsync(openingId: null);

        await NewEngine().RespondToBuyoutAsync(buyout, Fixtures.Id(1), accept: true, Ct);

        var flags = await HiredFlagsAsync();
        Assert.Equal(2, flags.Count);
        Assert.False(flags[theirs]);
        Assert.Single(flags, f => f.Value);
    }

    [Fact]
    public async Task Engine_matches_full_rerun()
    {
        await SeedMembers(1, 2, 3, 4);
        var a = await Post("Line cook A", spots: 2);
        var b = await Post("Line cook B");
        var c = await Post("Line cook C");
        await NewEngine().RespondToOfferAsync(a, Fixtures.Id(1), accept: true, Ct);
        await NewEngine().RespondToOfferAsync(a, Fixtures.Id(2), accept: false, Ct);
        await NewEngine().SetMemberStatusAsync(Fixtures.Id(3), MemberStatus.Paused, Ct);
        await NewEngine().SetOpeningStatusAsync(c, OpeningStatus.Paused, Ct);
        _clock.Advance(TimeSpan.FromHours(Queue.OfferHours + 1));
        await NewEngine().TickAsync(Ct);
        await NewEngine().SetMemberStatusAsync(Fixtures.Id(3), MemberStatus.Available, Ct);
        await NewEngine().SetOpeningStatusAsync(c, OpeningStatus.Open, Ct);
        Assert.NotEmpty(await Line(b));

        var before = await Snapshot();
        var offers = await NewEngine().RerunAsync(Ct);

        Assert.Empty(offers);
        Assert.Equal(before, await Snapshot());
    }

    private async Task<List<string>> Snapshot()
    {
        await using var db = NewDb();
        var rows = new List<string>();
        rows.AddRange(await db.Openings.AsNoTracking().OrderBy(o => o.Id).Select(o => $"{o.Id} {o.Status}").ToListAsync(Ct));
        rows.AddRange(await db.Members.AsNoTracking().OrderBy(m => m.Id).Select(m => $"{m.Id} {m.Status} {m.LastPlaced}").ToListAsync(Ct));
        rows.AddRange((await db.QueueEntries.AsNoTracking().OrderBy(e => e.OpeningId).ThenBy(e => e.Position).ToListAsync(Ct))
            .Select(e => $"{e.OpeningId} {e.Position} {e.MemberId} {e.Tier} {e.SameCity} {e.State} {e.OfferedAt:O} {e.RespondBy:O} {e.RespondedAt:O}"));
        rows.Add($"placements {await db.Placements.CountAsync(Ct)}");
        return rows;
    }
}
