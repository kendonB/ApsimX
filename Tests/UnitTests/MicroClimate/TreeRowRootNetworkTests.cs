using System;
using System.Linq;
using APSIM.Core;
using Models;
using Models.Core;
using Models.Functions;
using Models.PMF;
using Models.PMF.Organs;
using Models.PMF.SimplePlantModels;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.Soils.Nutrients;
using Models.Surface;
using Models.WaterModel;
using Models.Zones;
using Moq;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowRootNetworkTests
{
    [Test]
    public void WaterSupplyUsesTheNeighbouringSoilsLayersAndExtractionCoefficients()
    {
        var pasture = new RootedPasture([100], [50, 50]);
        pasture.Alley.Soil.Node.FindChild<SoilCrop>(recurse: true).KL = [0, 1];
        Utilities.InjectLink(pasture.Roots, "klModifier", new Constant("klModifier", 1));
        new Events(pasture.Roots).PublishToModelAndChildren("PostPhenology", [pasture.Roots, EventArgs.Empty]);
        pasture.Alley.Depth = 100;
        pasture.Alley.RootProportions = [1, 1];

        // Each 50 mm layer contains 5 mm above the crop's 0.20 lower limit.
        var soil = new ZoneWaterAndN((RectangularZone)pasture.Alley.Soil.Parent) { Water = [15, 15] };
        Assert.That(pasture.Roots.CalculateWaterSupply(soil), Is.EqualTo(new[] { 0d, 5d }).Within(1e-9));
    }

    [Test]
    public void ImpenetrableAlleySubsoilLimitsOnlyTheAlleyRootFront()
    {
        var pasture = new RootedPasture([100, 100], [100, 100]);
        pasture.Alley.Soil.Node.FindChild<SoilCrop>(recurse: true).XF = [1, 0];
        pasture.Row.Depth = pasture.Alley.Depth = 90;
        pasture.Roots.RootDepthStressFactor = new Constant("RootDepthStressFactor", 1);
        pasture.Roots.RootFrontVelocity = 50;
        pasture.Roots.MaximumRootDepth = 200;

        pasture.Roots.GrowRootDepth();

        Assert.That(pasture.Row.Depth, Is.EqualTo(140).Within(1e-9));
        Assert.That(pasture.Alley.Depth, Is.EqualTo(100).Within(1e-9));
    }

    [Test]
    public void PlantWaterPotentialIsWeightedByLiveRootMassInEachSoil()
    {
        static double WaterPotential(double rowWidth, double alleyWidth)
        {
            var pasture = new RootedPasture([100], [100], rowWidth, alleyWidth);
            pasture.SetRootMasses(rowGrams: 3, alleyGrams: 1);
            ((WaterBalance)pasture.Row.WaterBalance).Water = [20];   // LL15
            ((WaterBalance)pasture.Alley.WaterBalance).Water = [40]; // DUL
            return pasture.Roots.PlantWaterPotentialFactor;
        }

        Assert.That(WaterPotential(2, 3), Is.EqualTo(0.25).Within(1e-9));
        Assert.That(WaterPotential(4, 1), Is.EqualTo(0.25).Within(1e-9));
    }

    [Test]
    public void NewRootsFollowRelativeWaterExtractionWithinTheAlley()
    {
        static double[] Allocate(double topWithdrawal, double bottomWithdrawal)
        {
            var pasture = new RootedPasture([50, 50], [50, 50]);
            pasture.SetRootMasses(rowGrams: 2, alleyGrams: 3);
            pasture.Row.WaterUptake = [-1, -1];
            pasture.Alley.WaterUptake = [-topWithdrawal, -bottomWithdrawal];
            foreach (var state in pasture.Roots.ZoneStates)
            {
                state.Depth = 100;
                state.RootProportions = [1, 1];
                state.CalculateRAw();
                state.nutrient = Mock.Of<INutrient>();
            }
            pasture.Partition(growthGrams: 4, residueGrams: 0);
            Assert.That(pasture.LiveRootGrams,
                        Is.EqualTo(9).Within(1e-9), "5 g of initial roots plus 4 g of growth");
            return pasture.Alley.LayerLive.Select(layer => layer.Wt - 1.5).ToArray();
        }

        var lowerLayerFavoured = Allocate(1, 3);
        var upperLayerFavoured = Allocate(3, 1);
        Assert.That(lowerLayerFavoured[1], Is.GreaterThan(lowerLayerFavoured[0]));
        Assert.That(upperLayerFavoured, Is.EqualTo(lowerLayerFavoured.Reverse()).Within(1e-9));
    }

    [Test]
    public void RootRemovalTransfersDryMatterAndNitrogenToSoilExactlyOnce()
    {
        var pasture = new RootedPasture([50, 50], [50, 50]);
        pasture.SetRootMasses(rowGrams: 2, alleyGrams: 3);
        var rowSoil = new ResidueReceiver(pasture.Row);
        var alleySoil = new ResidueReceiver(pasture.Alley);

        pasture.Partition(growthGrams: 0, residueGrams: 4);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pasture.LiveRootGrams, Is.EqualTo(1).Within(1e-9));
            Assert.That(rowSoil.DryMatterG + alleySoil.DryMatterG, Is.EqualTo(4).Within(1e-6), "Soil dry matter (g)");
            Assert.That(rowSoil.NitrogenG + alleySoil.NitrogenG, Is.EqualTo(0.1).Within(1e-7), "Soil nitrogen (g)");
        }
    }

    [Test]
    public void EndingRootsReturnsTheirMassToEachZoneAtItsOwnArea()
    {
        var pasture = new RootedPasture([100], [100]);
        pasture.SetRootMasses(rowGrams: 2, alleyGrams: 3);
        var rowSoil = new ResidueReceiver(pasture.Row);
        var alleySoil = new ResidueReceiver(pasture.Alley);

        pasture.Roots.endRoots();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rowSoil.DryMatterG, Is.EqualTo(2).Within(1e-6));
            Assert.That(alleySoil.DryMatterG, Is.EqualTo(3).Within(1e-6));
            Assert.That(pasture.LiveRootGrams, Is.Zero.Within(1e-9));
        }
    }

    [Test]
    public void RootLengthDensityUsesTheVolumeOfThePlantedSoil()
    {
        static double Density(double rowAreaM2)
        {
            var pasture = new RootedPasture([100], [100], rowWidth: rowAreaM2);
            Utilities.InjectLink(pasture.Roots, "specificRootLength", new Constant("specificRootLength", 100));
            pasture.SetRootMasses(rowGrams: rowAreaM2, alleyGrams: 0);
            return pasture.Roots.LengthDensity[0];
        }

        // 1 g of roots per m² yields 100,000 mm of root per 100,000,000 mm³ of soil.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Density(2), Is.EqualTo(0.001).Within(1e-9), "2 m² row");
            Assert.That(Density(4), Is.EqualTo(0.001).Within(1e-9), "4 m² row");
        }
    }

    private sealed class ResidueReceiver
    {
        public double DryMatterG { get; private set; }
        public double NitrogenG { get; private set; }

        public ResidueReceiver(NetworkZoneState state)
        {
            var nutrient = new Mock<INutrient>();
            nutrient.Setup(n => n.DoIncorpFOM(It.IsAny<FOMLayerType>())).Callback<FOMLayerType>(fom =>
            {
                DryMatterG += fom.Layer.Sum(layer => (double)layer.FOM.amount) * state.Area * 1000;
                NitrogenG += fom.Layer.Sum(layer => (double)layer.FOM.N) * state.Area * 1000;
            });
            state.nutrient = nutrient.Object;
        }
    }

    private sealed class RootedPasture
    {
        private readonly Organ root;
        public RootNetwork Roots { get; }
        public double LiveRootGrams => Roots.ZoneStates.SelectMany(z => z.LayerLive).Sum(layer => layer.Wt);
        public NetworkZoneState Row => Roots.PlantZone;
        public NetworkZoneState Alley => Roots.ZoneStates.Single(z => z.Name == "Alley");

        public RootedPasture(double[] rowLayers, double[] alleyLayers, double rowWidth = 2, double alleyWidth = 3)
        {
            var pasture = Utilities.GetModelFromResource<Plant>("SPRUM");
            var settings = new SprumPastureInstance { Name = "Grass", GRINZ = true };
            var row = CreateZone("Row", rowWidth, rowLayers);
            var alley = CreateZone("Alley", alleyWidth, alleyLayers);
            row.Children.AddRange([pasture, settings]);
            var day = new DateTime(2000, 10, 3);
            var clock = new Clock { Name = "Clock", StartDate = day, EndDate = day };
            var simulation = new Simulation
            {
                Children = [clock, new MockSummary(), new SoilArbitrator(), row, alley]
            };
            Node.Create(simulation);
            Utilities.ResolveLinks(simulation);
            root = pasture.Node.FindChild<Organ>("Root");
            Utilities.CallEvent(clock, "SimulationCommencing");
            Utilities.CallEvent(pasture, "SimulationCommencing");
            var events = new Events(root);
            events.ConnectEvents();
            events.PublishToModelAndChildren("Commencing", [simulation, EventArgs.Empty]);
            settings.Establish();
            Roots = root.Node.FindChild<RootNetwork>();
        }

        // Set absolute root mass in each soil, spread equally across its layers, with 2.5% N.
        public void SetRootMasses(double rowGrams, double alleyGrams)
        {
            foreach (var state in Roots.ZoneStates)
            {
                double grams = state == Row ? rowGrams : alleyGrams;
                for (int i = 0; i < state.LayerLive.Length; i++)
                {
                    state.LayerLive[i] = RootMass(grams / state.LayerLive.Length);
                    state.LayerDead[i].Clear();
                }
            }
            SetOrganMass(rowGrams + alleyGrams);
        }

        public void Partition(double growthGrams, double residueGrams)
        {
            // Organ allocation precedes partition to its root layers in the production sequence.
            SetOrganMass(root.Live.Wt + growthGrams - residueGrams);
            var zero = RootMass(0);
            Roots.PartitionBiomassThroughSoil(reAllocated: zero, reTranslocated: zero, allocated: RootMass(growthGrams),
                senesced: zero, detached: zero, liveRemoved: zero, deadRemoved: zero,
                liveToResidues: RootMass(residueGrams), deadToResidues: zero);
        }

        private OrganNutrientsState RootMass(double grams) => new(new NutrientPoolsState(grams * root.Cconc, 0, 0),
            new NutrientPoolsState(0.025 * grams, 0, 0), root.Cconc);

        private void SetOrganMass(double grams)
        {
            var mass = RootMass(grams);
            root.Live.Set(mass.Carbon, mass.Nitrogen);
            root.Dead.Clear();
        }

        private static RectangularZone CreateZone(string name, double width, double[] thickness)
        {
            var ones = Enumerable.Repeat(1d, thickness.Length).ToArray();
            var lowerLimit = Enumerable.Repeat(0.2, thickness.Length).ToArray();
            var physical = new Physical
            {
                Name = "Physical", Thickness = thickness, LL15 = lowerLimit,
                DUL = Enumerable.Repeat(0.4, thickness.Length).ToArray(), BD = ones,
                Children = [new SoilCrop { Name = "SPRUMSoil", LL = lowerLimit, XF = ones.ToArray(), KL = ones.ToArray() }]
            };
            var soil = new Soil
            {
                Children = [physical, new Water(), new WaterBalance(), new Nutrient(),
                            new Solute("NO3", new double[thickness.Length]), new Solute("NH4", new double[thickness.Length])]
            };
            return new RectangularZone(1, width) { Name = name, CanopyType = "TreeRow", Children = [soil] };
        }
    }
}
