using APSIM.Core;
using Models.Core;
using Models.PMF;
using Models.PMF.Organs;
using Models.Soils;
using Models.WaterModel;
using Models.Zones;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowSoilWaterTests
{
    [Test]
    public void AlleyRootWithdrawsWaterOnlyFromTheSpecifiedSoilLayers()
    {
        var row = CreateZone("Row", 1);
        var alley = CreateZone("Alley", 2);
        var roots = new RootNetwork();
        var rootOrgan = new Organ { Name = "Root", Children = [roots] };
        var crop = new Plant { Name = "AlleyCrop", Children = [rootOrgan] };
        alley.Children.Add(crop);
        var simulation = new Simulation { Children = [row, alley] };
        Node.Create(simulation);
        new Links().Resolve(simulation, allLinks: true);

        var rowSoil = new NetworkZoneState(crop, row.Node.FindChild<Soil>(), crop.Node);
        var alleySoil = new NetworkZoneState(crop, alley.Node.FindChild<Soil>(), crop.Node);
        roots.ZoneStates.AddRange([rowSoil, alleySoil]);
        var rowWater = row.Node.FindChild<WaterBalance>(recurse: true);
        var alleyWater = alley.Node.FindChild<WaterBalance>(recurse: true);
        rowWater.Water = [30, 60];
        alleyWater.Water = [25, 50];

        roots.DoWaterUptake([1, 2], alley.Name);

        Assert.Multiple(() =>
        {
            Assert.That(alleyWater.SWmm, Is.EqualTo(new double[] { 24, 48 }).Within(1e-10));
            Assert.That(rowWater.SWmm, Is.EqualTo(new double[] { 30, 60 }).Within(1e-10));
            Assert.That(alleySoil.WaterUptake, Is.EqualTo(new double[] { -1, -2 }));
        });
    }

    private static RectangularZone CreateZone(string name, double width)
    {
        var physical = new Physical { Thickness = [100, 200] };
        var soil = new Soil { Children = [physical, new Water(), new WaterBalance()] };
        return new RectangularZone(10, width) { Name = name, Children = [soil] };
    }
}
