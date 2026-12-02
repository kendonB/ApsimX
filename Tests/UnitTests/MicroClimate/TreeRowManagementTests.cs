using System;
using APSIM.Core;
using APSIM.Shared.Utilities;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Zones;
using NUnit.Framework;
using static UnitTests.MicroClimateTests.TreeRowOrchard;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowManagementTests
{
    [Test]
    public void TreeInterceptionIncludesItsLeafAndWoodCanopies()
    {
        var orchard = new TreeRowOrchard(MatureHedge());
        orchard.Organ("Leaf").Node.FindChild<EnergyBalance>().LightProfile = [new() { AmountOnGreen = 8 }];
        orchard.Organ("Wood").Node.FindChild<EnergyBalance>().LightProfile = [new() { AmountOnDead = 2 }];

        var interception = orchard.Plant.Node.FindChild<IFunction>("RadiationIntercepted");
        Assert.That(interception.Value(), Is.EqualTo(10), "Whole-tree interception (MJ)");
    }

    [Test]
    public void EmptySummerPruningCalendarProducesNoPruningEvent()
    {
        var tree = MatureHedge();
        tree.SummerPruneDates = [];
        var orchard = new TreeRowOrchard(tree);
        int pruningEvents = 0;
        tree.Pruning += (_, _) => pruningEvents++;

        orchard.ManageOn(new DateTime(2002, 1, 15));

        Assert.That(pruningEvents, Is.Zero);
        Assert.That(orchard.RowResidue.MassGrams + orchard.AlleyResidue.MassGrams, Is.Zero);
    }

    [Test]
    public void FruitIsPickedTheConfiguredNumberOfDaysAfterBloomAcrossLeapDay()
    {
        var tree = MatureHedge();
        tree.DateMaxBloom = "01-Nov";
        tree.DAFMaxSize = 130;
        var orchard = new TreeRowOrchard(tree, residueOrgan: "Fruit");
        var fruit = orchard.Organ("Fruit");
        fruit.Node.FindChild<Constant>("InitialWt").FixedValue = 100;
        orchard.InitialiseOrganDistribution("Fruit");
        Assert.That(fruit.Live.Wt, Is.EqualTo(100).Within(1e-8));

        // The bloom after establishment is 1 November 2003; 29 February 2004 falls before picking.
        DateTime pickingDay = new DateTime(2003, 11, 1).AddDays(130);
        orchard.ManageOn(pickingDay.AddDays(-1));
        Assert.That(fruit.Live.Wt, Is.EqualTo(100).Within(1e-8));
        orchard.ManageOn(pickingDay);
        Publish(fruit, "DoPotentialPlantGrowth");
        Assert.That(fruit.LiveRemoved.Wt, Is.EqualTo(100).Within(1e-8));
        Assert.That(fruit.Live.Wt, Is.Zero.Within(1e-8));
    }

    [Test, NonParallelizable]
    public void CalibratingAnotherHemispherePreservesDefaultBudBreakForNewTrees()
    {
        var orchard = new TreeRowOrchard(MatureHedge());
        var weather = orchard.Plant.Node.Find<Models.Climate.Weather>();
        string before = new StrumTreeInstance().BudBreakDate;

        void SetLatitudeAndCalculateCultivar(string latitude)
        {
            var header = new ApsimTextFile();
            header.AddConstant("latitude", latitude, "degrees", "");
            Utilities.InjectLink(weather, "reader", header);
            orchard.Tree.CoeffCalc();
        }

        try
        {
            SetLatitudeAndCalculateCultivar("40");
            Assert.That(new StrumTreeInstance().BudBreakDate, Is.EqualTo(before));
        }
        finally
        {
            SetLatitudeAndCalculateCultivar("-40");
        }
    }

    [Test]
    public void EndingTheTreeTransfersRemainingLeavesToTheSoil()
    {
        var orchard = new TreeRowOrchard(MatureHedge());
        var leaf = orchard.Organ("Leaf");
        leaf.Node.FindChild<Constant>("InitialWt").FixedValue = 100;
        orchard.InitialiseOrganDistribution("Leaf");
        Assert.That(leaf.Live.Wt, Is.EqualTo(100).Within(1e-8));

        Publish(leaf, "PlantEnding");
        Publish(leaf, "DoCatchYesterday");

        Assert.That(leaf.Wt, Is.Zero.Within(1e-8));
        Assert.That(orchard.RowResidue.MassGrams + orchard.AlleyResidue.MassGrams, Is.EqualTo(100).Within(1e-8));
    }

    [Test]
    public void OverhangingCrownDistributesPrunedLeafAndNitrogenAcrossTheTwoSoils()
    {
        var tree = MatureHedge();
        tree.MaximumLeafBiomass = 100;
        var orchard = new TreeRowOrchard(tree);
        orchard.InitialiseOrganDistribution("Leaf", "Wood");
        var leaf = orchard.Organ("Leaf");
        Assert.That(leaf.Live.Wt, Is.EqualTo(300).Within(1e-8));
        double initialNitrogen = leaf.N;

        tree.Prune(fracWoodToResidue: 0, fracLeafToResidue: 0.1);

        // Of the 3 m canopy width, 2 m are above the row and 1 m above the alley.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(orchard.RowResidue.MassGrams, Is.EqualTo(20).Within(1e-8));
            Assert.That(orchard.AlleyResidue.MassGrams, Is.EqualTo(10).Within(1e-8));
            Assert.That(initialNitrogen, Is.Positive);
            Assert.That(orchard.RowResidue.NitrogenGrams, Is.EqualTo(initialNitrogen * 0.1 * 2 / 3).Within(1e-8));
            Assert.That(orchard.AlleyResidue.NitrogenGrams, Is.EqualTo(initialNitrogen * 0.1 / 3).Within(1e-8));
        }
    }

    [Test]
    public void PickingExportsLiveFruitAndReturnsDeadFruitToOrchardSoils()
    {
        var orchard = new TreeRowOrchard(MatureHedge(), residueOrgan: "Fruit");
        var fruit = orchard.Organ("Fruit");
        fruit.Node.FindChild<Constant>("InitialWt").FixedValue = 100;
        orchard.InitialiseOrganDistribution("Fruit");
        fruit.Dead.Set(fruit.Live * 0.2, fruit.Live.Cconc);
        Assert.That(fruit.Dead.Wt, Is.EqualTo(20).Within(1e-8));

        orchard.Tree.Pick();
        Publish(fruit, "DoPotentialPlantGrowth");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fruit.LiveRemoved.Wt, Is.EqualTo(100).Within(1e-8));
            Assert.That(orchard.RowResidue.MassGrams + orchard.AlleyResidue.MassGrams, Is.EqualTo(20).Within(1e-8));
            Assert.That(fruit.Wt, Is.Zero.Within(1e-8));
        }
    }

    [Test]
    public void HavingARowAlongsideTheAlleyDoesNotMakeTheAlleyAValidTreeLocation()
    {
        var row = new RectangularZone(1, 1) { Name = "Row" };
        var alley = new RectangularZone(1, 1) { Name = "Alley" };
        var error = Assert.Catch(() => TreeRowScenario.EstablishTree(MatureHedge(), row, alley, plantingZone: alley));
        Assert.That(error.GetBaseException().Message, Does.Contain("Row"));
    }

    [Test]
    public void CrownShapeAffectsTheWoodMassOfIsolatedTrees()
    {
        double WoodGrams(StrumTreeInstance.TreeShape shape)
        {
            var tree = MatureHedge();
            tree.InterRowSpacing = tree.RowSpacing = 6;
            tree.MatureWidth = tree.MaturePrunedWidth = 2;
            tree.CrownShape = shape;
            var wood = new TreeRowOrchard(tree).Organ("Wood");
            wood.initialiseBiomass();
            return wood.Wt;
        }

        double roundGrams = WoodGrams(StrumTreeInstance.TreeShape.Round);
        double squareGrams = WoodGrams(StrumTreeInstance.TreeShape.Square);
        Assert.That(roundGrams, Is.Positive.And.LessThan(squareGrams));
    }

    [Test]
    public void WinterLeafStockUsesEvergreenCrownFootprintAndDeciduousDormancy()
    {
        double LeafGrams(string treeType)
        {
            var tree = MatureHedge();
            tree.TreeType = treeType;
            tree.MatureWidth = tree.MaturePrunedWidth = 4;
            tree.MaximumLeafBiomass = 100;
            var leaf = new TreeRowOrchard(tree).Organ("Leaf");
            leaf.initialiseBiomass();
            return leaf.Wt;
        }

        // At 1 m in-row spacing, a 4 m wide hedge represents 4 m² of crown per tree.
        Assert.That(LeafGrams("Evergreen"), Is.EqualTo(400).Within(1e-8));
        Assert.That(LeafGrams("Deciduous"), Is.Zero.Within(1e-8));
    }
}
