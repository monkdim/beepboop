using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;

namespace OneTwoPunch.Core.Tests;

public sealed class SageScholarButtonTests
{
    private const uint Scholar = 28, Sage = 40;
    private const RotationMode SingleHeal = RotationMode.Extra1, SingleRegen = RotationMode.Extra2,
        GroupHeal = RotationMode.Extra3, GroupRegen = RotationMode.Extra4;

    private static RotationSession Session(uint job, WeaveStyle weave = WeaveStyle.Single) =>
        new(JobRegistry.Create(job)!, new RotationSettings { UseOpener = false, WeaveStyle = weave });

    private static SnapshotBuilder Ally(uint job) =>
        new SnapshotBuilder().Job(job).Gauge(s => s.TargetIsHostile = false);

    private static uint Pick(RotationSession session, RotationMode mode, CombatSnapshot state, IActionState actions)
    {
        var suggestion = session.Resolve(mode, state, actions);
        return suggestion.IsIdle ? 0 : suggestion.Action.Id;
    }

    [Theory]
    [InlineData(Sage, 24283, 24297, 24296, 24294, 24299, 24288)]
    [InlineData(Scholar, 17869, 16539, 190, 7437, 3583, 16537)]
    public void SetupUsesSixDistinctSlotsAndLeavesManualShieldsAlone(uint job, uint st, uint aoe,
        uint heal, uint sustain, uint group, uint regen)
    {
        var rotation = JobRegistry.Create(job)!;
        Assert.Equal(st, rotation.SingleTargetButton.Id);
        Assert.Equal(aoe, rotation.AoeButton.Id);
        Assert.Equal(new[] { heal, sustain, group, regen },
            rotation.ExtraButtons.Take(rotation.ActiveExtraCount(false)).Select(b => b.Host.Id));
        Assert.All(rotation.ExtraButtons, b => Assert.True(b.IdleWhenUnavailable));
    }

    [Theory]
    [InlineData(SingleHeal, 45, 24296, 24284)]
    [InlineData(GroupHeal, 52, 24299, 24286)]
    public void SageUsesAvailableGallFirstAndNeverConvertsABurstHealToAShield(
        RotationMode mode, byte unlock, uint ability, uint spell)
    {
        var session = Session(Sage);
        var actions = new FakeActionState();
        var state = Ally(Sage).Build();
        uint Next() => Pick(session, mode, state, actions);
        Assert.Equal(spell, Next());
        state.Gauges.Sage.Addersgall = 1;
        Assert.Equal(ability, Next());
        actions.OnCooldown(ability, 8);
        Assert.Equal(spell, Next());
        actions.OnCooldown(ability, 0);
        state.Level = (byte)(unlock - 1);
        Assert.Equal(spell, Next());
        state.Level = unlock;
        Assert.Equal(ability, Next());
        state.Gauges.Sage.Eukrasia = true;
        Assert.Equal(ability, Next());
        state.Gauges.Sage.Addersgall = 0;
        Assert.Equal(0u, Next());
        state.Gauges.Sage.Eukrasia = false;
        state.SelfStatuses = [new(2606, 20, 1)];
        Assert.Equal(0u, Next());
        state.SelfStatuses = [];
        actions.Resolving(spell, mode == SingleHeal ? 24291u : 24292u);
        Assert.Equal(0u, Next());
    }

    [Fact]
    public void SoteriaRequiresOurSelectedKardiaPartnerAndDropsImmediatelyOnTargetChange()
    {
        var session = Session(Sage);
        var actions = new FakeActionState();
        var state = Ally(Sage).Debuff(2605, 0).Gcd(1.8f).Build();
        uint Next() => Pick(session, SingleRegen, state, actions);
        Assert.Equal(24294u, Next());
        state.TargetStatuses = [];
        Assert.Equal(0u, Next());
        state.TargetStatuses = [new(2605, 0, 1)];
        state.TargetIsHostile = true;
        Assert.Equal(0u, Next());
        state.TargetIsHostile = false;
        actions.OnCooldown(24294, 40);
        Assert.Equal(0u, Next());
    }

    [Theory]
    [InlineData(Sage, 20, 24288)]
    [InlineData(Sage, 59, 24288)]
    [InlineData(Sage, 60, 24302)]
    [InlineData(Scholar, 20, 16537)]
    [InlineData(Scholar, 100, 16537)]
    public void GroupRegensWaitOnCooldownWithoutUsingShieldsOrMitigation(uint job, byte level, uint regen)
    {
        var session = Session(job);
        var state = Ally(job).Level(level).Build();
        var actions = new FakeActionState();
        Assert.Equal(regen, Pick(session, GroupRegen, state, actions));
        actions.OnCooldown(regen, 30);
        Assert.Equal(0u, Pick(session, GroupRegen, state, actions));
        state.Level = 19;
        Assert.Equal(0u, Pick(session, GroupRegen, state, new FakeActionState()));
    }

    [Fact]
    public void ScholarProtectsFeyUnionDuringRepeatedPressesAndOtherHealing()
    {
        var session = Session(Scholar);
        var state = Ally(Scholar).Gcd(1.5f).Build();
        var actions = new FakeActionState();
        uint Next(RotationMode mode) => Pick(session, mode, state, actions);
        state.Gauges.Scholar.FairyGauge = 9;
        Assert.Equal(0u, Next(SingleRegen));
        state.Gauges.Scholar.FairyGauge = 10;
        Assert.Equal(7437u, Next(SingleRegen));
        actions.Resolving(7437, 7869);
        Assert.Equal(0u, Next(SingleRegen));
        Assert.Equal(0u, Next(GroupRegen));
        state.Gauges.Scholar.Aetherflow = 1;
        Assert.Equal(3583u, Next(GroupHeal));
        actions.Resolving(7437, 7437);
        state.Gauges.Scholar.SeraphActive = true;
        Assert.Equal(0u, Next(SingleRegen));
        Assert.Equal(16537u, Next(GroupRegen));
        Assert.Equal(3583u, Next(GroupHeal));
        state.Gauges.Scholar.SeraphActive = false;
        state.SelfStatuses = [new(791, 20, 1)];
        Assert.Equal(0u, Next(SingleRegen));
        Assert.Equal(0u, Next(GroupRegen));
        Assert.Equal(3583u, Next(GroupHeal));
    }

    [Theory]
    [InlineData(58, 186)]
    [InlineData(95, 186)]
    [InlineData(96, 37013)]
    [InlineData(100, 37013)]
    public void ScholarGroupUsesInstantHealsThenRequiresConfirmedEmergencyTactics(byte level, uint spell)
    {
        var session = Session(Scholar);
        var actions = new FakeActionState();
        var state = Ally(Scholar).Level(level).Build();
        uint Next() => Pick(session, GroupHeal, state, actions);
        state.Gauges.Scholar.Aetherflow = 1;
        if (level >= 76)
            Assert.Equal(16543u, Next());
        actions.OnCooldown(16543, 20);
        Assert.Equal(3583u, Next());
        state.Gauges.Scholar.Aetherflow = 0;
        Assert.Equal(3586u, Next());
        session.NotifyActionUsed(3586);
        actions.OnCooldown(3586, 15);
        Assert.Equal(0u, Next()); // The game has yet to confirm the conversion.
        state.SelfStatuses = [new(792, 12, 1)];
        actions.OnCooldown(16543, 0);
        Assert.Equal(spell, Next());
        actions.Unusable(spell);
        Assert.Equal(level >= 76 ? 16543u : 0u, Next());
        actions.Usable(spell).OnCooldown(16543, 30);
        state.SelfStatuses = [];
        Assert.Equal(0u, Next());
        state.Level = 57;
        actions.OnCooldown(3586, 0);
        Assert.Equal(0u, Next());
    }

    [Fact]
    public void EmergencyTacticsMustCoverTheQueueAndCastAndNeedsEnoughMpToStart()
    {
        var session = Session(Scholar);
        var actions = new FakeActionState().OnCooldown(16543, 20);
        var state = Ally(Scholar).Gcd(1.6f).Mp(899).Build();
        uint Next() => Pick(session, GroupHeal, state, actions);
        Assert.Equal(0u, Next());
        state.Mp = 900;
        Assert.Equal(3586u, Next());
        state.SelfStatuses = [new(792, 3.5f, 1)];
        Assert.Equal(0u, Next());
        state.SelfStatuses = [new(792, 3.5f, 1), new(3884, 7, 1)];
        Assert.Equal(37016u, Next());
        state.SelfStatuses = [new(792, 3.5f, 1), new(3884, 1, 1)];
        Assert.Equal(0u, Next());
        state.SelfStatuses = [new(792, 8, 1)];
        state.IsCasting = true;
        Assert.Equal(0u, Next());
        state.IsCasting = false;
        Assert.Equal(37013u, Next());
    }

    [Fact]
    public void ScholarUsesPreparedEffectsWithoutActivatingPlannedCooldowns()
    {
        var session = Session(Scholar);
        var state = Ally(Scholar).Buff(1896).Build();
        var actions = new FakeActionState().Unusable(16543);
        Assert.Equal(3583u, Pick(session, GroupHeal, state, actions));
        Assert.Equal(190u, Pick(session, SingleHeal, state, actions));
        state.SelfStatuses = [new(792, 10, 1), new(3884, 20, 1)];
        Assert.Equal(37016u, Pick(session, GroupHeal, state, actions));
        state.SelfStatuses = [new(792, 10, 1), new(3885, 20, 1)];
        Assert.Equal(37013u, Pick(session, GroupHeal, state, actions));
        state.SelfStatuses = [];
        actions.Unusable(37013);
        Assert.Equal(0u, Pick(session, GroupHeal, state, actions));
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void ScholarSpendsAllThreeStacksAndRechecksHealingAfterEachUse(RotationMode mode)
    {
        var session = Session(Scholar);
        var state = new SnapshotBuilder().Job(Scholar).Enemies(4).Gcd(1.5f).Build();
        var actions = new FakeActionState().OnCooldown(7436, 80);
        uint Next(RotationMode button) => Pick(session, button, state, actions);
        Assert.Equal(166u, Next(mode));
        session.NotifyActionUsed(166);
        actions.OnCooldown(166, 60);
        for (byte stacks = 3; stacks > 0; stacks--)
        {
            state.Gauges.Scholar.Aetherflow = stacks;
            session.NotifyActionUsed(mode == RotationMode.Aoe ? 25866u : 25865u);
            state.Now += 2.5;
            Assert.Equal(189u, Next(SingleHeal));
            Assert.Equal(167u, Next(mode));
            session.NotifyActionUsed(167);
            Assert.NotEqual(167u, Next(mode));
        }
        state.Gauges.Scholar.Aetherflow = 0;
        Assert.Equal(190u, Next(SingleHeal));
        session.NotifyActionUsed(25865);
        state.Now += 2.5;
        Assert.NotEqual(167u, Next(mode));
        actions.OnCooldown(166, 0);
        state.Now += 2.5;
        Assert.Equal(166u, Next(mode));
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget)]
    [InlineData(RotationMode.Aoe)]
    public void ScholarBurstWinsOverLucidAndAetherflow(RotationMode mode)
    {
        var state = new SnapshotBuilder().Job(Scholar).Enemies(4).Mp(3000).Gcd(1.6f).Build();
        var actions = new FakeActionState();
        Assert.Equal(7436u, Pick(Session(Scholar), mode, state, actions));
        state.SelfStatuses = [new(3882, 20, 1)];
        Assert.Equal(37012u, Pick(Session(Scholar), mode, state, actions));
        state.SelfStatuses = [];
        actions.OnCooldown(7436, 90).Resolving(7436, 37012);
        Assert.Equal(37012u, Pick(Session(Scholar), mode, state, actions));
        state.InCombat = false;
        actions.Resolving(7436, 7436);
        Assert.NotEqual(166u, Pick(Session(Scholar), mode, state, actions));
    }

    [Theory]
    [InlineData(66, 24304)]
    [InlineData(82, 24316)]
    public void SageUsesToxikonForMovementOrNearbyPacksAndChecksStocks(byte level, uint toxikon)
    {
        var state = new SnapshotBuilder().Job(Sage).Level(level).Enemies(4).Moving()
            .Debuff(level == 66 ? 2614u : 2616u).Build();
        var actions = new FakeActionState();
        state.Gauges.Sage.Addersting = 1;
        state.TargetDistance = 12;
        Assert.Equal(toxikon, Pick(Session(Sage), RotationMode.SingleTarget, state, actions));
        state.TargetDistance = 4;
        var phlegma = level == 66 ? 24289u : 24313u;
        Assert.Equal(phlegma, Pick(Session(Sage), RotationMode.Aoe, state, actions));
        actions.OnCooldown(phlegma, 22);
        state.IsMoving = false;
        Assert.Equal(toxikon, Pick(Session(Sage), RotationMode.Aoe, state, actions));
        state.Gauges.Sage.Addersting = 0;
        Assert.Equal(level == 66 ? 24297u : 24315u, Pick(Session(Sage), RotationMode.Aoe, state, actions));
    }

    [Theory]
    [InlineData(Scholar, 16540, 25866)]
    [InlineData(Sage, 24290, 24315)]
    public void AreaDamageNeedsAPackAndDoesNotRequireAnEnemySelectionInAPack(uint job, uint single, uint area)
    {
        var state = new SnapshotBuilder().Job(job).Enemies(1).Build();
        var actions = new FakeActionState();
        Assert.Equal(single, Pick(Session(job), RotationMode.Aoe, state, actions));
        state.HasTarget = false;
        state.EnemiesInAoeRange = 3;
        Assert.Equal(area, Pick(Session(job), RotationMode.Aoe, state, actions));
    }

    [Theory]
    [InlineData(Sage)]
    [InlineData(Scholar)]
    public void HealingSlotsRespectEverySyncLevelAndNeverSpendAPlainShield(uint job)
    {
        var actions = new FakeActionState();
        for (byte level = 1; level <= 100; level++)
        {
            var session = Session(job);
            var state = Ally(job).Level(level).Debuff(2605, 0).Build();
            state.Gauges.Scholar.FairyGauge = 60;
            state.Gauges.Scholar.Aetherflow = 3;
            state.Gauges.Sage.Addersgall = 3;
            uint Next(RotationMode mode) => Pick(session, mode, state, actions);
            if (job == Sage)
            {
                Assert.Equal(level >= 45 ? 24296u : level >= 2 ? 24284u : 0u, Next(SingleHeal));
                Assert.Equal(level >= 35 ? 24294u : 0u, Next(SingleRegen));
                Assert.Equal(level >= 52 ? 24299u : level >= 10 ? 24286u : 0u, Next(GroupHeal));
                Assert.Equal(level >= 60 ? 24302u : level >= 20 ? 24288u : 0u, Next(GroupRegen));
            }
            else
            {
                Assert.Equal(level >= 45 ? 189u : level >= 4 ? 190u : 0u, Next(SingleHeal));
                Assert.Equal(level >= 70 ? 7437u : 0u, Next(SingleRegen));
                Assert.Equal(level >= 76 ? 16543u : level >= 52 ? 3583u : 0u, Next(GroupHeal));
                Assert.Equal(level >= 20 ? 16537u : 0u, Next(GroupRegen));
            }
        }
    }

    [Theory]
    [InlineData(RotationMode.SingleTarget, 24314)]
    [InlineData(RotationMode.Aoe, 37032)]
    public void SageFinishesPreparedDotsAndNeverOverwritesTheOtherDot(RotationMode mode, uint dot)
    {
        var state = new SnapshotBuilder().Job(Sage).Enemies(3).Gcd(1.6f)
            .Gauge(s => s.TargetDistance = 4).Build();
        var actions = new FakeActionState();
        Assert.Equal(37033u, Pick(Session(Sage), mode, state, actions));
        state.Gauges.Sage.Eukrasia = true;
        Assert.Equal(dot, Pick(Session(Sage), mode, state, actions));
        state.Gauges.Sage.Eukrasia = false;
        state.GcdRemaining = 0;
        state.TargetStatuses = [new(mode == RotationMode.Aoe ? 2616u : 3897u, 22, 1)];
        Assert.Equal(24313u, Pick(Session(Sage), mode, state, actions));
    }

    [Theory]
    [InlineData(2, 17864)]
    [InlineData(26, 17865)]
    [InlineData(45, 17865)]
    [InlineData(46, 16539)]
    [InlineData(82, 25866)]
    public void ScholarUsesItsLearnedDamageRotationInSyncedPacks(byte level, uint expected)
    {
        var state = new SnapshotBuilder().Job(Scholar).Level(level).Enemies(3).Build();
        Assert.Equal(expected, Pick(Session(Scholar), RotationMode.Aoe, state, new FakeActionState()));
    }
}
