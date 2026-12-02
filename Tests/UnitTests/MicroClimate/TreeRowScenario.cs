using System;
using System.Collections.Generic;
using APSIM.Core;
using Models;
using Models.Core;
using Models.Interfaces;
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
        var events = new Events(simulation);
        var args = new object[] { simulation, EventArgs.Empty };
        events.PublishToModelAndChildren("StartOfSimulation", args);
        events.PublishToModelAndChildren("DoEnergyArbitration", args);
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
