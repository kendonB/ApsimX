using System;
using System.Collections.Generic;
using System.Linq;
using APSIM.Core;
using APSIM.Shared.Utilities;
using Models;
using Models.Core;
using Models.Functions;
using Models.Interfaces;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Soils;
using Models.WaterModel;
using Models.Zones;
using UnitTests.Weather;

namespace UnitTests.MicroClimateTests;

internal sealed class TreeRowScenario
{
    private readonly Simulation simulation;

    public RectangularZone Row { get; }
    public RectangularZone Alley { get; }
    public MicroClimate MicroClimate { get; }
    public MockWeather Weather { get; }

    public TreeRowScenario(double rowWidth, double? alleyWidth, IModel tree, IModel alleyVegetation,
                           double length = 20, bool alleyFirst = false, ZoneAgregate report = null)
    {
        var clock = new MockClock { Name = "Clock", Today = new DateTime(2025, 1, 15) };
        Weather = new MockWeather
        {
            Name = "Weather",
            Radn = 20,
            MaxT = 25,
            MinT = 12,
            Latitude = -40,
            VP = 12,
            AirPressure = 1010,
            Wind = 2
        };
        MicroClimate = new MicroClimate
        {
            Name = "MicroClimate",
            ReferenceHeight = 2,
            SoilHeatFluxFraction = 0.4,
            NightInterceptionFraction = 0.5,
            Children = new List<IModel> { new AtmosphericPotentialEvaporation { Name = "AtmosphericPotentialEvaporation" } }
        };
        Row = CreateZone("Row", length, rowWidth, tree);
        simulation = new Simulation
        {
            Name = "Simulation",
            Children = new List<IModel> { clock, Weather, new MockSummary { Name = "Summary" }, MicroClimate }
        };
        if (alleyWidth is double width)
        {
            Alley = CreateZone("Alley", length, width, alleyVegetation);
            simulation.Children.AddRange(alleyFirst ? new[] { Alley, Row } : new[] { Row, Alley });
        }
        else
            simulation.Children.Add(Row);
        if (report != null)
            simulation.Children.Add(report);
        Node.Create(simulation);
        new Links().Resolve(simulation, allLinks: true);
    }

    public void RunEnergyBalance()
    {
        new Events(simulation).PublishToModelAndChildren("StartOfSimulation", [simulation, EventArgs.Empty]);
        RunDailyEnergyArbitration();
    }

    public void RunDailyEnergyArbitration()
    {
        new Events(simulation).PublishToModelAndChildren("DoEnergyArbitration", [simulation, EventArgs.Empty]);
    }

    public static Plant EstablishTree(StrumTreeInstance tree, RectangularZone row, RectangularZone alley, RectangularZone plantingZone = null)
    {
        var plant = Utilities.GetModelFromResource<Plant>("STRUM");
        var soil = new Soil
        {
            Name = "Soil", Children = [new Physical
            {
                Name = "Physical", Thickness = [300],
                Children = [new SoilCrop { Name = "STRUMSoil", XF = [1], KL = [1] }]
            }]
        };
        (plantingZone ?? row).Children.AddRange([tree, plant, soil]);
        var solstice = new DateTime(2001, 6, 21);
        var clock = new Clock { Name = "Clock", StartDate = solstice, EndDate = solstice };
        var weather = new Models.Climate.Weather { Name = "Weather" };
        var simulation = new Simulation
        {
            Name = "Simulation", Children = [clock, weather, new MockSummary { Name = "Summary" }, row, alley]
        };
        Node.Create(simulation);
        Utilities.ResolveLinks(simulation);
        // Establishment uses latitude to determine the winter solstice.
        var weatherHeader = new ApsimTextFile();
        weatherHeader.AddConstant("latitude", "-40", "degrees", "");
        Utilities.InjectLink(weather, "reader", weatherHeader);
        Utilities.CallEvent(clock, "SimulationCommencing");
        Utilities.CallEvent(plant, "SimulationCommencing");
        new Events(tree).PublishToModelAndChildren("StartOfSimulation", [tree, EventArgs.Empty]);
        return plant;
    }

    public static Plant CreateGreenPasture(out EnergyBalance canopy)
    {
        var grass = (Plant)Resource.Instance.GetModel("SPRUM");
        var leaf = grass.Children.Single(child => child.Name == "Leaf");
        canopy = leaf.Children.OfType<EnergyBalance>().Single();
        grass.Children = [leaf];
        leaf.Children = [canopy];
        canopy.Children = [new Constant("GreenCover", 0.5), new Constant("StomatalConductanceCO2Modifier", 1)];
        canopy.Height = canopy.Depth = 500;
        canopy.LAI = 1;
        canopy.R50 = 100;
        return grass;
    }

    private static WaterBalance CreateSoilWater()
    {
        return new WaterBalance
        {
            Name = "WaterBalance",
            Salb = 0.13,
            Children = new List<IModel> { new EvaporationModel { Name = "EvaporationModel" } }
        };
    }

    private static RectangularZone CreateZone(string name, double length, double width, IModel vegetation)
    {
        var zone = new RectangularZone(length, width)
        {
            Name = name,
            CanopyType = "TreeRow",
            Children = new List<IModel>
            {
                new Soil { Name = "Soil", Children = new List<IModel> { CreateSoilWater() } }
            }
        };
        if (vegetation != null)
            zone.Children.Add(vegetation);
        return zone;
    }
}

internal class TreeRowCanopy : Model, ICanopy
{
    public string CanopyType => "TestCanopy";
    public double Albedo => 0.2;
    public double Gsmax { get; set; } = 0.01;
    public double R50 { get; set; } = 100;
    public double LAI { get; set; }
    public double LAITotal => LAI;
    public double CoverGreen { get; set; }
    public double CoverTotal => CoverGreen;
    public double Height { get; set; }
    public double Depth { get; set; }
    public double Width { get; set; }
    public double PotentialEP { get; set; }
    public double WaterDemand { get; set; }
    public CanopyEnergyBalanceInterceptionlayerType[] LightProfile { get; set; }
}
