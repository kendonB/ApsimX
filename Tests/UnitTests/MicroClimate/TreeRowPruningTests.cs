using Models.Functions;
using Models.PMF.SimplePlantModels;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowPruningTests
{
    private const double InitialLeafGrams = 100;

    [Test]
    public void WinterPruningLeavesFoliageOnTheTreeWhenCrownDimensionsAreUnchanged()
    {
        Assert.That(LeafResidueAfterWinterPruning(prunedWidth: 4), Is.Zero);
    }

    [Test]
    public void WinterPruningCannotSendMoreLeafToResidueThanTheHedgeContains()
    {
        Assert.That(LeafResidueAfterWinterPruning(prunedWidth: 1.5),
                    Is.Positive.And.LessThanOrEqualTo(InitialLeafGrams), "Leaf residue from one tree (g)");
    }

    private static double LeafResidueAfterWinterPruning(double prunedWidth)
    {
        var tree = new StrumTreeInstance
        {
            Name = "Hedge", TreeType = "Evergreen", CrownShape = StrumTreeInstance.TreeShape.Square,
            RowSpacing = 5, InterRowSpacing = 1, AlleyZoneWidthFrac = 0.6, AgeAtSimulationStart = 7,
            MatureWidth = 4, MaturePrunedWidth = prunedWidth, MatureHeight = 3, MaturePrunedHeight = 3,
            EndLeafFallDate = "21-Jun", DateMaxBloom = "15-Oct"
        };
        var orchard = new TreeRowOrchard(tree);
        var leaf = orchard.Organ("Leaf");
        leaf.Node.FindChild<Constant>("InitialWt").FixedValue = InitialLeafGrams;
        leaf.initialiseBiomass();
        orchard.Organ("Wood").initialiseBiomass();
        Assert.That(leaf.Live.Wt, Is.EqualTo(InitialLeafGrams).Within(1e-8));

        TreeRowOrchard.Publish(tree, "DoManagement");
        return orchard.RowResidue.MassGrams + orchard.AlleyResidue.MassGrams;
    }
}
