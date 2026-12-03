using OneTwoPunch.Core.Engine;
using OneTwoPunch.Core.Jobs;
using OneTwoPunch.Core.Model;
using Xunit;

namespace OneTwoPunch.Core.Tests;

public sealed class AstrologianTargetCountTests
{
    [Theory]
    [InlineData(1, false, "Combust II")]
    [InlineData(1, true, "Malefic")]
    [InlineData(2, false, "Gravity")]
    public void GravityButtonUsesSingleTargetDamageAgainstOneEnemy(int enemies, bool dotActive, string expected)
    {
        var session = new RotationSession(JobRegistry.Create(33)!,
            new RotationSettings { AoeFallsBackToSingleTarget = false, UseOpener = false });
        var builder = new SnapshotBuilder().Job(33).Level(50).Gcd(0).Enemies(enemies);
        if (dotActive)
            builder.Debuff(843, 25);

        Assert.Equal(expected, session.Resolve(RotationMode.Aoe, builder.Build(), new FakeActionState()).Action.Name);
    }
}
