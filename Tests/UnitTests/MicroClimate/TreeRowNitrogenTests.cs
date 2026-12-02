using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.Organs;
using Models.PMF.Phen;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowNitrogenTests
{
    [TestCase(false, 0, 2, 0, TestName = "RowRootsSupplyTwoGramsTowardsFourGramsOfNitrogenDemand")]
    [TestCase(true, 3, 1.6, 2.4, TestName = "RootsInBothZonesMeetFourGramsOfDemandFromFiveGramsAvailable")]
    public void NitrateSupplyAndUptakeReflectRootedArea(bool rootsInAlley, double alleySupplyG,
                                                        double rowUptakeG, double alleyUptakeG)
    {
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var biomass = tree.Children.OfType<BiomassArbitrator>().Single();
        var uptake = tree.Children.OfType<RootUptakesArbitrator>().Single();
        var leaf = new Organ { Name = "Leaf", Children = [new OrganNutrientDelta { Name = "Nitrogen" }] };
        var roots = new RootNetwork
        {
            Children = [new Constant("kno3", 1), new Constant("knh4", 0),
                        new Constant("nUptakeSWFactor", 1), new Constant("maxDailyNUptake", 10)]
        };
        var root = new Organ { Name = "Root", Cconc = 0.4, Children = [roots, new OrganNutrientDelta { Name = "Nitrogen" }] };
        var phenology = new Phenology { Children = [new GenericPhase { Name = "Growing", IsEmerged = true }] };
        tree.Children = [new Cultivar { Name = "TestCultivar" }, phenology, leaf, root, biomass, uptake];
        biomass.Children = [new PlantNutrientsDelta { Name = "Nitrogen" }];

        var row = CreateZone("Row", width: 2);
        row.Children.Add(tree);
        var alley = CreateZone("Alley", width: 3);
        var soilArbitrator = new SoilArbitrator();
        var simulation = new Simulation { Children = [new MockClock(), new MockSummary(), soilArbitrator, row, alley] };
        Node.Create(simulation);
        new Links().Resolve(simulation, allLinks: true);
        object[] args = [simulation, EventArgs.Empty];
        new Events(biomass).PublishToModelAndChildren("Commencing", args);
        var plantEvents = new Events(uptake);
        plantEvents.ConnectEvents();
        plantEvents.PublishToModelAndChildren("Commencing", args);
        tree.Sow("TestCultivar", population: 1, depth: 100, rowSpacing: 250);

        foreach (var zone in new[] { row, alley })
        {
            zone.Node.FindChild<WaterBalance>(recurse: true).Water = [30];
            if (zone == alley && !rootsInAlley)
                continue;
            var state = new NetworkZoneState(tree, zone.Node.FindChild<Soil>(), tree.Node) { Depth = 100 };
            state.LayerLive[0].Set(new NutrientPoolsState(1, 0, 0), new NutrientPoolsState());
            roots.ZoneStates.Add(state);
            if (zone == row)
                roots.PlantZone = state;
        }
        var areas = roots.ZoneStates.Select(z => z.Area).ToList();
        roots.NitrogenUptakeSupply = new PlantWaterOrNDelta(areas);
        roots.NitrogenTakenUp = new PlantWaterOrNDelta(areas);
        // Fixed canopy demand is in grams per tree. The moist soil has 20 kg N/ha
        // as nitrate, and live roots can extract up to 10 kg N/ha in this day.
        leaf.Nitrogen.Demands = new NutrientPoolsState(4, 0, 0);
        leaf.Nitrogen.PriorityScaledDemand = leaf.Nitrogen.Demands;
        var events = new Events(soilArbitrator);
        events.PublishToModelAndChildren("StartOfSimulation", args);
        events.PublishToModelAndChildren("DoNutrientArbitration", args);

        // 1 kg/ha is 0.1 g/m². Reconcile the plant's reported kg with the loss
        // from each soil, including the alley when roots are confined to the row.
        double rowLossG = (20 - row.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.1 * 2;
        double alleyLossG = (20 - alley.Node.FindChild<Solute>("NO3", recurse: true).kgha[0]) * 0.1 * 3;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(uptake.NitrogenDemand.Amount * 1000, Is.EqualTo(4).Within(1e-9), "Plant demand (g N)");
            Assert.That(uptake.NitrogenSupply.AmountByZone.Select(kg => kg * 1000),
                        Is.EqualTo(new[] { 2d, alleySupplyG }).Within(1e-9), "Available supply by zone (g N)");
            Assert.That(rowLossG, Is.EqualTo(rowUptakeG).Within(1e-9), "Loss from row soil (g N)");
            Assert.That(alleyLossG, Is.EqualTo(alleyUptakeG).Within(1e-9), "Loss from alley soil (g N)");
            Assert.That(uptake.NitrogenUptake.AmountByZone.Select(kg => kg * 1000),
                        Is.EqualTo(new[] { rowLossG, alleyLossG }).Within(1e-9), "Plant uptake by zone (g N)");
            Assert.That(leaf.Nitrogen.DemandsAllocated.Total, Is.EqualTo(rowUptakeG + alleyUptakeG).Within(1e-9),
                        "N allocated to the leaf (g)");
        }
    }

    private static RectangularZone CreateZone(string name, double width)
    {
        var soil = new Soil
        {
            Children = [new Physical { Thickness = [100], BD = [1], LL15 = [0.1], DUL = [0.3] },
                        new Water(), new WaterBalance(), new Solute("NO3", [20]), new Solute("NH4", [0])]
        };
        return new RectangularZone(1, width) { Name = name, CanopyType = "TreeRow", Children = [soil] };
    }
}
