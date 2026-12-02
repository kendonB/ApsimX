using System;
using APSIM.Core;
using System.Linq;
using Models.Core;
using Models.Core.Run;
using Models.Functions;
using Models.PMF;
using Models.PMF.Phen;
using NUnit.Framework;
using static UnitTests.MicroClimateTests.TreeRowOrchard;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowSeasonalCanopyTests
{
    [Test]
    public void CrownRegrowsToTheConfiguredHeightAndChangesAlleyClearance()
    {
        var orchard = new TreeRowOrchard(MatureHedge());
        var leaf = orchard.Organ("Leaf").Node.FindChild<EnergyBalance>();
        var height = leaf.Node.FindChild<IFunction>("Tallness");
        var depth = leaf.Node.FindChild<IFunction>("Deepness");

        orchard.Plant.Phenology.Stage = 3;
        double prunedHeight = height.Value();
        double prunedDepth = depth.Value();
        Assert.That(GrassInterception(prunedHeight, prunedDepth, 2, 1500), Is.Positive);

        orchard.Plant.Phenology.Stage = 5;
        double matureHeight = height.Value();
        double matureDepth = depth.Value();
        // The 1.5 m grass lies below the 2 m pruned crown base and above the 1 m regrown base.
        var overlap = Assert.Catch(() => GrassInterception(matureHeight, matureDepth, 2, 1500));
        Assert.That(overlap.GetBaseException().Message, Does.Contain("Height of the alley canopy"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(prunedHeight, Is.EqualTo(3000).Within(1e-8), "Pruned crown top (mm)");
            Assert.That(prunedHeight - prunedDepth, Is.EqualTo(2000).Within(1e-8), "Pruned crown base (mm)");
            Assert.That(matureHeight - matureDepth, Is.EqualTo(1000).Within(1e-8), "Regrown crown base (mm)");
            Assert.That(matureHeight, Is.EqualTo(4000).Within(1e-8), "Regrown crown top (mm)");
        }
    }

    [Test]
    public void ScheduledSummerPruningOpensTheCanopyAboveAlleyGrass()
    {
        var tree = MatureHedge();
        tree.SummerPruneDates = ["15-Jan"];
        tree.FRemoveSummerPrune = 0.5;
        var orchard = new TreeRowOrchard(tree);
        orchard.Plant.Phenology.Stage = 5;
        orchard.InitialiseOrganDistribution("Leaf", "Wood");

        var canopy = orchard.Organ("Leaf").Node.FindChild<EnergyBalance>();
        var lai = canopy.Node.FindChild<IFunction>("GreenAreaIndex");
        var accumulatedLai = ((Model)lai).Node.FindChild<AccumulateFunctionGeneral>("Accumulated", recurse: true);
        Publish(accumulatedLai, "SubscribeToEvents");
        Utilities.InjectLink(accumulatedLai, "AccumulatedValue", 2.0);

        double height = canopy.Node.FindChild<IFunction>("Tallness").Value();
        double depth = canopy.Node.FindChild<IFunction>("Deepness").Value();
        Assert.That(lai.Value(), Is.EqualTo(2).Within(1e-8));
        double unprunedGrass = GrassInterception(height, depth, lai.Value(), 500);

        orchard.ManageOn(new DateTime(2002, 1, 15));
        Publish(accumulatedLai, "EndOfDay");
        Assert.That(lai.Value(), Is.EqualTo(1).Within(1e-8));
        Assert.That(GrassInterception(height, depth, lai.Value(), 500), Is.GreaterThan(unprunedGrass));
    }

    private static double GrassInterception(double treeHeight, double treeDepth, double treeLai, double grassHeight)
    {
        // Use the dimensions from the cultivar and the same optical properties in both calculations.
        var crown = new TreeRowCanopy
        {
            Name = "Tree", Height = treeHeight, Depth = treeDepth, Width = 3000, LAI = treeLai,
            CoverGreen = 1 - Math.Exp(-0.5 * treeLai)
        };
        var grass = new TreeRowCanopy
        {
            Name = "Grass", Height = grassHeight, Depth = grassHeight, LAI = 1, CoverGreen = 0.5
        };
        var scenario = new TreeRowScenario(2, 3, crown, grass, length: 1);
        scenario.RunEnergyBalance();
        return grass.LightProfile.Sum(layer => layer.AmountOnGreen);
    }

    [Test]
    public void MeetingWaterDemandThroughoutTheSeasonPreservesFruitingBudSurvival()
    {
        var season = FollowingSeason(waterAllocatedMm: 2);
        Assert.That(season.budSurvival, Is.EqualTo(1).Within(1e-8),
                    "The previous season's water stress should reduce bud survival only when demand was unmet");
    }

    [Test]
    public void NextSeasonsFruitCountRetainsThePreviousSeasonsWaterStress()
    {
        var watered = FollowingSeason(waterAllocatedMm: 2);
        var dry = FollowingSeason(waterAllocatedMm: 0);
        Assert.That(watered.fruitCount, Is.Positive);
        Assert.That(dry.fruitCount, Is.LessThan(watered.fruitCount));
    }

    private static (double budSurvival, double fruitCount) FollowingSeason(double waterAllocatedMm)
    {
        var orchard = new TreeRowOrchard(MatureHedge());
        var plant = orchard.Plant;
        var leaf = orchard.Organ("Leaf").Node.FindChild<EnergyBalance>();
        var fruit = orchard.Organ("Fruit");
        var stress = plant.Node.FindChild<AccumulateFunctionGeneral>("AccumulatedWaterStress");
        var survival = fruit.Node.FindChild<SetOnEvent>("NextYearsFruitingBudSurvival");

        Publish(stress, "Commencing");
        Publish(stress, "SubscribeToEvents");
        stress.AccumulateToday = true;
        leaf.PotentialEP = 2;
        leaf.WaterAllocation = waterAllocatedMm;
        var clock = orchard.Clock;
        clock.StartDate = new DateTime(2001, 12, 1);
        clock.EndDate = clock.StartDate.AddDays(89);
        new Events(clock).PublishToModelAndChildren("DoCommence", [clock, new CommenceArgs()]);

        new Events(survival).PublishToModelAndChildren("PhaseChanged",
            [plant, new PhaseChangedType { StageName = "SpringDormant" }]);

        // Restore water and close last year's accumulation. Fruit number now uses the stored survival fraction.
        leaf.WaterAllocation = 2;
        new Events(stress).PublishToModelAndChildren("PhaseChanged",
            [plant, new PhaseChangedType { StageName = "StartFullCanopy" }]);
        Publish(stress, "EndOfDay");
        Assert.That(stress.Value(), Is.Zero.Within(1e-8));
        return (survival.Value(), fruit.Node.FindChild<IFunction>("Number").Value());
    }
}
