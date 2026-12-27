using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Jobs.Samurai;
using OneTwoPunch.Core.Model;
using Xunit;
using A = OneTwoPunch.Core.Jobs.Samurai.SamuraiActions;
namespace OneTwoPunch.Core.Tests;
public sealed class SamuraiAoeTargetTests
{
    [Theory]
    [InlineData(70,0u,7496u,1.8f,25,0)]
    [InlineData(52,0u,7490u,1.8f,50,0)]
    [InlineData(80,0u,16487u,1.8f,0,3)]
    [InlineData(96,3855u,36964u,1.8f,50,0)]
    [InlineData(90,2959u,25781u,0f,0,0)]
    [InlineData(76,4216u,16486u,0f,0,0)]
    public void TargetedDamageCanUseFallbackRecipients(byte level,uint buff,uint expected,float gcd,byte kenki,byte meditation)
    {
        var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
        var builder=new SnapshotBuilder().Job(34).Level(level).Enemies(5).Gcd(gcd).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Gauge(s=>
        {
            s.HasTarget=false;s.TargetIsHostile=false;s.InDowntime=true;
            s.Gauges.Samurai.Kenki=kenki;s.Gauges.Samurai.Meditation=meditation;
        });
        if(buff!=0)builder.Buff(buff);
        var snapshot=builder.Build();
        var actions=new FakeActionState().OnCooldown(A.Ikishoten.Id,90).OnCooldown(A.MeikyoShisui.Id,30).Unusable(A.KaeshiNamikiri.Id);
        if (expected == A.Zanshin.Id) actions.OnCooldown(A.HissatsuGuren.Id, 45);
        Assert.Equal(expected,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
        Assert.NotEqual(expected,session.Resolve(RotationMode.SingleTarget,snapshot,actions).Action.Id);
        actions.Unusable(expected);
        Assert.NotEqual(expected,session.Resolve(RotationMode.Aoe,snapshot,actions).Action.Id);
    }
    [Fact]
    public void FallbackExcludesMovementUtilityAndSelfCenteredActions()
    {
        foreach(var action in new[]{A.ThirdEye,A.Tengentsu,A.HissatsuGyoten,A.HissatsuYaten,A.SecondWind,A.Bloodbath,A.Meditate,A.MeikyoShisui,A.Ikishoten,A.Fuko,A.Mangetsu,A.Oka,A.TenkaGoken,A.TendoGoken,A.HissatsuKyuten})
            Assert.False(SamuraiEnemyTarget.IsTargetedDamage(action.Id));
        foreach(var action in new[]{A.Fuga,A.HissatsuGuren,A.HissatsuSenei,A.HissatsuShinten,A.Shoha,A.OgiNamikiri,A.KaeshiNamikiri,A.Zanshin,A.MidareSetsugekka,A.TendoSetsugekka,A.Hakaze,A.Kasha})
            Assert.True(SamuraiEnemyTarget.IsTargetedDamage(action.Id));
    }
    [Theory]
    [InlineData(50,7499u)]
    [InlineData(68,16482u)]
    public void NearbyEnemiesKeepAoeCooldownsActiveWithoutASelectedEnemy(byte level,uint expected)
    {
        var session=new RotationSession(JobRegistry.Create(34)!,new RotationSettings {UseOpener=false,SuggestionHoldSeconds=0});
        var snapshot=new SnapshotBuilder().Job(34).Level(level).Gcd(1.8f).Enemies(4).Buff(A.Fugetsu.Id,40).Buff(A.Fuka.Id,40).Gauge(s=>
        {
            s.HasTarget=false;s.TargetIsHostile=false;s.InDowntime=true;
        }).Build();
        Assert.Equal(expected,session.Resolve(RotationMode.Aoe,snapshot,new FakeActionState()).Action.Id);
        snapshot.EnemiesInAoeRange=0;
        Assert.NotEqual(expected,session.Resolve(RotationMode.Aoe,snapshot,new FakeActionState()).Action.Id);
    }
}
