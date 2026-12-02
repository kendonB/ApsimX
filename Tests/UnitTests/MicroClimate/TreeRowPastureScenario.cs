using System;
using APSIM.Core;
using Models;
using Models.Core;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Soils;
using Models.Soils.Arbitrator;
using Models.Soils.Nutrients;
using Models.WaterModel;
using Models.Zones;

namespace UnitTests.MicroClimateTests;

internal sealed class TreeRowPastureScenario
{
    public Plant Plant { get; }
    public SprumPastureInstance Settings { get; }
    public RectangularZone Row { get; }
    public RectangularZone Alley { get; }
    public Clock Clock { get; }
    public SoilArbitrator SoilArbitrator { get; }
    public RootNetwork Roots => Plant.Node.FindChild<Organ>("Root").Node.FindChild<RootNetwork>();

    public TreeRowPastureScenario()
    {
        Plant = Utilities.GetModelFromResource<Plant>("SPRUM");
        Settings = new SprumPastureInstance { Name = "Grass" };
        Row = CreateZone("Row", 2);
        Alley = CreateZone("Alley", 3);
        Alley.Children.AddRange([Plant, Settings]);
        SoilArbitrator = new SoilArbitrator();
        var day = new DateTime(2000, 10, 3);
        Clock = new Clock { Name = "Clock", StartDate = day, EndDate = day };
        var simulation = new Simulation
        {
            Name = "Simulation", Children = [Clock, new MockSummary(), SoilArbitrator, Row, Alley]
        };
        Node.Create(simulation);
        Utilities.ResolveLinks(simulation);
        var root = Plant.Node.FindChild<Organ>("Root");
        var uptake = Plant.Node.FindChild<RootUptakesArbitrator>();
        object[] args = [simulation, EventArgs.Empty];
        Utilities.CallEvent(Clock, "SimulationCommencing");
        Utilities.CallEvent(Plant, "SimulationCommencing");
        foreach (var component in new Model[] { root, uptake })
        {
            var events = new Events(component);
            events.ConnectEvents();
            events.PublishToModelAndChildren("Commencing", args);
        }
    }

    private static RectangularZone CreateZone(string name, double width)
    {
        var physical = new Physical
        {
            Name = "Physical", Thickness = [100],
            Children = [new SoilCrop { Name = "SPRUMSoil", LL = [0.2], XF = [1], KL = [1] }]
        };
        var soil = new Soil
        {
            Children = [physical, new Water(), new WaterBalance(), new Nutrient(),
                        new Solute("NO3", [0]), new Solute("NH4", [0])]
        };
        return new RectangularZone(1, width) { Name = name, CanopyType = "TreeRow", Children = [soil] };
    }
}
