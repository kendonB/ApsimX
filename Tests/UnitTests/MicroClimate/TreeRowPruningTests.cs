using System;
using Models.Core;
using Models.Functions;
using Models.Interfaces;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Zones;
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
        var rowResidue = new LeafResidueRecorder();
        var alleyResidue = new LeafResidueRecorder();
        var row = new RectangularZone(1, 1) { Name = "Row", Children = [rowResidue] };
        var alley = new RectangularZone(1, 1) { Name = "Alley", Children = [alleyResidue] };
        var plant = TreeRowScenario.EstablishTree(tree, row, alley);
        var leaf = plant.Node.FindChild<Organ>("Leaf");
        leaf.Node.FindChild<Constant>("InitialWt").FixedValue = InitialLeafGrams;
        leaf.initialiseBiomass();
        plant.Node.FindChild<Organ>("Wood").initialiseBiomass();
        Assert.That(leaf.Live.Wt, Is.EqualTo(InitialLeafGrams).Within(1e-8));

        new Events(tree).PublishToModelAndChildren("DoManagement", [tree, EventArgs.Empty]);

        // The residue receivers take kg/ha. Sum both zones' transfers in grams for the one-tree cell.
        return 1000 * (row.Area * rowResidue.LeafKgPerHa + alley.Area * alleyResidue.LeafKgPerHa);
    }

    private sealed class LeafResidueRecorder : Model, ISurfaceOrganicMatter
    {
        public double Cover => 0;
        public double LeafKgPerHa { get; private set; }

        public void Add(double mass, double n, double p, string type, string name, double fractionStanding = 0,
                        double no3 = -1, double nh4 = -1)
        {
            if (name == "Leaf")
                LeafKgPerHa += mass;
        }
    }
}
