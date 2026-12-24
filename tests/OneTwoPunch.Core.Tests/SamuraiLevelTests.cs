using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;
namespace OneTwoPunch.Core.Tests;
public sealed class SamuraiLevelTests
{
    [Fact]
    public void LearnedComboBranchesProgressAtEverySyncedLevel()
    {
        for (byte level=1; level<=100; level++)
        {
            var session = new RotationSession(JobRegistry.Create(34)!, new RotationSettings { UseOpener=false, SuggestionHoldSeconds=0 });
            var actions = new FakeActionState().Unusable(A.KaeshiNamikiri.Id);
            var snapshot = new SnapshotBuilder().Job(34).Level(level).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Combo(level>=92 ? A.Gyofu.Id : A.Hakaze.Id).Build();
            var result=session.Resolve(RotationMode.SingleTarget,snapshot,actions).Action;
            var expected=level>=50 ? A.Yukikaze : level>=40 ? A.Shifu : level>=30 ? A.Jinpu : level>=18 ? A.Shifu : level>=4 ? A.Jinpu : A.Hakaze;
            Assert.Equal(expected.Id,result.Id);
            Assert.True(result.Level<=level);
        }
    }
    [Fact]
    public void MeikyoSpendsAllThreeMissingSenWithBuffsAlreadyUp()
    {
        var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
        var snapshot=new SnapshotBuilder().Job(34).Level(50).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Buff(A.MeikyoShisuiBuff.Id).Debuff(A.HiganbanaBuff.Id,50).Build();
        var actions=new FakeActionState();
        Assert.Equal(A.Yukikaze.Id,session.Resolve(RotationMode.SingleTarget,snapshot,actions).Action.Id);
        snapshot.Gauges.Samurai.HasSetsu=true;
        Assert.Equal(A.Kasha.Id,session.Resolve(RotationMode.SingleTarget,snapshot,actions).Action.Id);
        snapshot.Gauges.Samurai.HasKa=true;
        Assert.Equal(A.Gekko.Id,session.Resolve(RotationMode.SingleTarget,snapshot,actions).Action.Id);
    }
    [Fact]
    public void AoeComboUsesOnlyLearnedActionsAtEveryLevel()
    {
        for(byte level=1;level<=100;level++)
        {
            var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
            var actions=new FakeActionState().Unusable(A.KaeshiNamikiri.Id);
            var starter=level>=86 ? A.Fuko : level>=26 ? A.Fuga : level>=92 ? A.Gyofu : A.Hakaze;
            var snapshot=new SnapshotBuilder().Job(34).Level(level).Enemies(5).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Combo(starter.Id).Build();
            var expected=level>=35 ? A.Mangetsu : level>=26 ? A.Fuga : level>=18 ? A.Shifu : level>=4 ? A.Jinpu : A.Hakaze;
            Assert.Equal(expected.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
            if(level>=45)
            {
                snapshot.Gauges.Samurai.HasGetsu=true;
                Assert.Equal(A.Oka.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
            }
        }
    }    [Theory]
    [InlineData(40)] [InlineData(44)]
    public void AoeBuildsMissingKaBeforeOkaUnlocks(byte level)
    {
        var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
        var snapshot=new SnapshotBuilder().Job(34).Level(level).Enemies(5).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Gauge(s=>s.Gauges.Samurai.HasGetsu=true).Build();
        var actions=new FakeActionState();
        Assert.Equal(A.Hakaze.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
        snapshot.LastComboAction=A.Hakaze.Id;snapshot.ComboTimeRemaining=20;
        Assert.Equal(A.Shifu.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
        snapshot.LastComboAction=A.Shifu.Id;
        Assert.Equal(A.Kasha.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
        snapshot.Gauges.Samurai.HasKa=true;
        Assert.Equal(A.TenkaGoken.Id,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
    }
    [Theory]
    [InlineData(52,7490u)] [InlineData(62,7491u)]
    public void AoeHasAKenkiSpenderBeforeAndAfterKyutenUnlocks(byte level,uint expected)
    {
        var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
        var snapshot=new SnapshotBuilder().Job(34).Level(level).Enemies(5).Gcd(1.6f).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Gauge(s=>s.Gauges.Samurai.Kenki=60).Build();
        Assert.Equal(expected,session.Resolve(RotationMode.Aoe,snapshot,new FakeActionState().OnCooldown(A.MeikyoShisui.Id,30)).Action.Id);
    }}
