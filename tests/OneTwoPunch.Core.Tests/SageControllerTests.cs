using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Healers;
using OneTwoPunch.Core.Model;
using Xunit;

namespace OneTwoPunch.Core.Tests;

public sealed class SageControllerTests
{
    private const RotationMode SingleHeal = RotationMode.Extra1, Sustain = RotationMode.Extra2,
        GroupHeal = RotationMode.Extra3, Regen = RotationMode.Extra4,
        SingleShield = RotationMode.Extra5, GroupShield = RotationMode.Extra6,
        Pneuma = RotationMode.Extra7, Raise = RotationMode.Extra8;

    private readonly FakeActionState actions = new();
    private readonly CombatSnapshot state = new SnapshotBuilder().Job(40).Gauge(s =>
    {
        s.TargetId = 42;
        s.TargetIsHostile = false;
        s.TargetDistance = 5;
    }).Build();
    private readonly RotationSession session = new(JobRegistry.Create(40)!,
        new RotationSettings { UseOpener = false, SageControllerLayout = true });

    private uint Next(RotationMode mode)
    {
        var suggestion = session.Resolve(mode, state, actions);
        return suggestion.IsIdle ? 0 : suggestion.Action.Id;
    }

    [Fact]
    public void ExistingPlayersKeepTheirHealingButtonsUntilTheyOptIn()
    {
        var settings = new RotationSettings { UseOpener = false };
        Assert.False(settings.SageControllerLayout);
        Assert.False(settings.SageAoePneuma);
        var original = new RotationSession(JobRegistry.Create(40)!, settings);
        Assert.Equal(24284u, original.Resolve(SingleHeal, state, actions).Action.Id);
        Assert.Equal(24286u, original.Resolve(GroupHeal, state, actions).Action.Id);
        Assert.True(original.Resolve(Sustain, state, actions).IsIdle);
        state.TargetStatuses = [new(2605, 0, 1)];
        Assert.Equal(24294u, original.Resolve(Sustain, state, actions).Action.Id);
        Assert.Equal(24302u, original.Resolve(Regen, state, actions).Action.Id);
        Assert.True(original.Resolve(SingleShield, state, actions).IsIdle);
        Assert.True(original.Resolve(GroupShield, state, actions).IsIdle);
        state.TargetIsHostile = true;
        Assert.True(original.Resolve(Pneuma, state, actions).IsIdle);
        state.TargetIsHostile = false;
        state.TargetIsDead = true;
        Assert.True(original.Resolve(Raise, state, actions).IsIdle);
    }

    [Fact]
    public void ExtraSlotsKeepTheControllerHostsInOrder()
    {
        var buttons = JobRegistry.Create(40)!.ExtraButtons;
        Assert.Equal(new uint[] { 24296, 24294, 24299, 24288, 24284, 24286, 24318, 24287 },
            buttons.Select(b => b.Host.Id));
        Assert.All(buttons, b => Assert.True(b.IdleWhenUnavailable));
    }

    [Theory]
    [InlineData(SingleHeal, 24296, 24284)]
    [InlineData(GroupHeal, 24299, 24286)]
    public void RhizomataRefillsOnlyForAnAvailableInstantHeal(RotationMode mode, uint instant, uint spell)
    {
        state.Level = 73;
        Assert.Equal(spell, Next(mode));
        state.Level = 74;
        actions.OnCooldown(instant, 10);
        Assert.Equal(spell, Next(mode));
        actions.OnCooldown(instant, 0);
        Assert.Equal(24309u, Next(mode));
        session.NotifyActionUsed(24309);
        actions.OnCooldown(24309, 90);
        state.Gauges.Sage.Addersgall = 1;
        Assert.Equal(instant, Next(mode));
        state.Gauges.Sage.Addersgall = 0;
        Assert.Equal(spell, Next(mode));
        state.Gauges.Sage.Eukrasia = true;
        Assert.Equal(0u, Next(mode));
    }

    [Fact]
    public void SustainOnlyAssignsKardiaToALivingSelectedAllyThenLeavesItThere()
    {
        state.HasTarget = false;
        Assert.Equal(0u, Next(Sustain));
        state.HasTarget = true;
        state.TargetIsHostile = true;
        Assert.Equal(0u, Next(Sustain));
        state.TargetIsHostile = false;
        state.TargetIsDead = true;
        Assert.Equal(0u, Next(Sustain));
        state.TargetIsDead = false;
        Assert.Equal(24285u, Next(Sustain));
        session.NotifyActionUsed(24285);
        state.SelfStatuses = [new(2604, 0, 1)];
        state.TargetId = 43;
        Assert.Equal(24294u, Next(Sustain));
        state.TargetIsHostile = true;
        Assert.Equal(24294u, Next(Sustain));
        actions.OnCooldown(24294, 45);
        state.TargetIsHostile = false;
        Assert.Equal(0u, Next(Sustain));
    }

    [Theory]
    [InlineData(59, 24288)]
    [InlineData(60, 24302)]
    public void PhysisNeverSpendsAPreparedShield(byte level, uint physis)
    {
        state.Level = level;
        state.Gauges.Sage.Eukrasia = true;
        Assert.Equal(physis, Next(Regen));
        actions.OnCooldown(physis, 30);
        Assert.Equal(0u, Next(Regen));
    }

    [Theory]
    [InlineData(SingleShield, 30, 24291)]
    [InlineData(SingleShield, 100, 24291)]
    [InlineData(GroupShield, 30, 24292)]
    [InlineData(GroupShield, 95, 24292)]
    [InlineData(GroupShield, 96, 37034)]
    public void ShieldsRequireBothEukrasiaAndEnoughMp(RotationMode mode, byte level, uint shield)
    {
        state.Level = 29;
        Assert.Equal(0u, Next(mode));
        state.Level = level;
        state.Mp = 799;
        Assert.Equal(0u, Next(mode));
        state.Mp = 800;
        Assert.Equal(24290u, Next(mode));
        session.NotifyActionUsed(24290);
        state.Now += 1;
        state.Gauges.Sage.Eukrasia = true;
        Assert.Equal(shield, Next(mode));
        state.Gauges.Sage.Eukrasia = false;
        actions.Resolving(mode == SingleShield ? 24284u : 24286u, shield);
        Assert.Equal(shield, Next(mode));
        state.Mp = 799;
        Assert.Equal(0u, Next(mode));
    }

    [Fact]
    public void ZoeIsSavedUntilPneumaCanHitAnEnemy()
    {
        Assert.Equal(0u, Next(Pneuma));
        state.TargetIsHostile = true;
        state.HasTarget = false;
        Assert.Equal(0u, Next(Pneuma));
        state.HasTarget = true;
        state.Level = 89;
        Assert.Equal(0u, Next(Pneuma));
        state.Level = 90;
        state.Mp = 699;
        Assert.Equal(0u, Next(Pneuma));
        state.Mp = 700;
        actions.OnCooldown(24318, 30);
        Assert.Equal(0u, Next(Pneuma));
        actions.OnCooldown(24318, 0);
        Assert.Equal(24300u, Next(Pneuma));
        session.NotifyActionUsed(24300);
        state.SelfStatuses = [new(2611, 25, 1)];
        Assert.Equal(24318u, Next(Pneuma));
        state.SelfStatuses = [];
        actions.OnCooldown(24300, 20);
        Assert.Equal(24318u, Next(Pneuma));
    }

    [Fact]
    public void RaiseReservesSwiftcastForASelectedDeadAllyAndRechecksTheTarget()
    {
        Assert.Equal(0u, Next(Raise));
        state.TargetIsDead = true;
        state.TargetHpFraction = 0;
        state.TargetIsHostile = true;
        Assert.Equal(0u, Next(Raise));
        state.TargetIsHostile = false;
        state.HasTarget = false;
        Assert.Equal(0u, Next(Raise));
        state.HasTarget = true;
        state.Mp = 2399;
        Assert.Equal(0u, Next(Raise));
        state.Mp = 2400;
        Assert.Equal(7561u, Next(Raise));
        session.NotifyActionUsed(7561);
        state.SelfStatuses = [new(167, 9, 1)];
        Assert.Equal(24287u, Next(Raise));
        state.TargetIsDead = false;
        state.TargetHpFraction = 0.25f;
        Assert.Equal(0u, Next(Raise));
    }

    [Fact]
    public void RaiseCanHardcastWhenSwiftcastIsUnavailableOrSyncedOut()
    {
        state.TargetIsDead = true;
        state.TargetHpFraction = 0;
        state.Level = 11;
        Assert.Equal(0u, Next(Raise));
        state.Level = 12;
        Assert.Equal(24287u, Next(Raise));
        state.Level = 100;
        actions.OnCooldown(7561, 30);
        Assert.Equal(24287u, Next(Raise));
        state.IsMoving = true;
        Assert.Equal(0u, Next(Raise));
        state.SelfStatuses = [new(167, 7, 1)];
        Assert.Equal(24287u, Next(Raise));
    }

    [Fact]
    public void CannotSpendSwiftcastOnAnIneligibleOrAlreadyRaisedTarget()
    {
        state.TargetIsDead = true;
        state.TargetHasPendingRaise = true;
        Assert.Equal(0u, Next(Raise));
        state.TargetHasPendingRaise = false;
        state.TargetDistance = 31;
        Assert.Equal(0u, Next(Raise));
        state.TargetDistance = 30;
        actions.Unusable(24287);
        Assert.Equal(0u, Next(Raise));
        actions.Usable(24287);
        Assert.Equal(7561u, Next(Raise));
        state.IsCasting = true;
        Assert.Equal(0u, Next(Raise));
    }

    [Fact]
    public void DisabledLayoutReleasesShieldAndRaiseSlotsWithoutChangingJobs()
    {
        Assert.Equal(24290u, Next(GroupShield));
        Assert.True(session.ApplySettings(new RotationSettings()));
        Assert.Equal(0u, Next(GroupShield));
        state.TargetIsDead = true;
        Assert.Equal(0u, Next(Raise));
        Assert.True(session.ApplySettings(new RotationSettings { SageControllerLayout = true }));
        Assert.Equal(7561u, Next(Raise));
    }

    [Fact]
    public void BeamButtonChecksPneumaItselfBeforeSpendingZoe()
    {
        state.TargetIsHostile = true;
        state.TargetDistance = 26;
        Assert.Equal(0u, Next(Pneuma));
        state.TargetDistance = 20;
        state.TargetIsDead = true;
        Assert.Equal(0u, Next(Pneuma));
        state.TargetIsDead = false;
        actions.Unusable(24318);
        Assert.Equal(0u, Next(Pneuma));
        actions.Usable(24318);
        Assert.Equal(24300u, Next(Pneuma));
    }

    [Fact]
    public void OnlyAnOptedInPackWithTwoLinedUpEnemiesCanSpendPneumaOnDamage()
    {
        state.TargetIsHostile = true;
        state.EnemiesInAoeRange = 3;
        state.TargetStatuses = [new(3897, 18, 1)];
        state.PneumaHitsAnotherEnemy = true;
        actions.OnCooldown(24313, 24);
        Assert.Equal(24315u, Next(RotationMode.Aoe));
        session.ApplySettings(new RotationSettings { SageAoePneuma = true });
        Assert.Equal(24312u, Next(RotationMode.SingleTarget));
        Assert.Equal(24318u, Next(RotationMode.Aoe));
        state.PneumaHitsAnotherEnemy = false;
        Assert.Equal(24315u, Next(RotationMode.Aoe));
        state.PneumaHitsAnotherEnemy = true;
        state.SelfStatuses = [new(2611, 12, 1)];
        Assert.Equal(24315u, Next(RotationMode.Aoe));
        state.SelfStatuses = [];
        state.EnemiesInAoeRange = 1;
        state.Now += 0.2;
        Assert.Equal(24312u, Next(RotationMode.Aoe));
    }

    [Theory]
    [InlineData(4, 0, 0.5f, true)]
    [InlineData(4, 3, 1, true)]
    [InlineData(4, 3.1f, 1, false)]
    [InlineData(-2, 0, 1, false)]
    [InlineData(27, 0, 1, false)]
    public void PneumaChecksTheBeamAndHitbox(float along, float across, float radius, bool expected)
    {
        Assert.Equal(expected, SageRotation.InPneumaLine(new(0, 4), new(across, along), radius));
        Assert.Equal(expected, SageRotation.InPneumaLine(new(4, 0), new(along, across), radius));
        Assert.False(SageRotation.InPneumaLine(default, new(along, across), radius));
    }
}
