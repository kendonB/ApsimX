using System;
using Models;
using Models.Core;
using Models.Interfaces;
using Models.PMF;
using Models.PMF.SimplePlantModels;
using Models.Zones;

namespace UnitTests.MicroClimateTests;

/// <summary>A mature STRUM tree in a one-tree cell, with separate residue receivers for both soils.</summary>
internal sealed class TreeRowOrchard
{
    public StrumTreeInstance Tree { get; }
    public Plant Plant { get; }
    public RectangularZone Row { get; }
    public RectangularZone Alley { get; }
    public ResidueReceiver RowResidue { get; }
    public ResidueReceiver AlleyResidue { get; }
    public Clock Clock => Plant.Node.Find<Clock>();

    public TreeRowOrchard(StrumTreeInstance tree, string residueOrgan = "Leaf")
    {
        Tree = tree;
        RowResidue = new ResidueReceiver(residueOrgan);
        AlleyResidue = new ResidueReceiver(residueOrgan);
        Row = new RectangularZone(1, 1) { Name = "Row", Children = [RowResidue] };
        Alley = new RectangularZone(1, 1) { Name = "Alley", Children = [AlleyResidue] };
        Plant = TreeRowScenario.EstablishTree(tree, Row, Alley);
    }

    public static StrumTreeInstance MatureHedge() => new()
    {
        Name = "Hedge", TreeType = "Evergreen", DateMaxBloom = "15-Oct", AgeAtSimulationStart = 12,
        RowSpacing = 5, InterRowSpacing = 1, AlleyZoneWidthFrac = 0.6,
        MatureWidth = 3, MaturePrunedWidth = 3, MatureHeight = 4, MaturePrunedHeight = 3,
        MatureCanopyBaseHeight = 1, MaturePrunedCanopyBaseHeight = 2
    };

    public Organ Organ(string name) => Plant.Node.FindChild<Organ>(name);

    public void InitialiseOrganDistribution(params string[] organNames)
    {
        var dimensions = Plant.Node.FindChild<DimensionsOverZones>();
        object[] sowing = [Plant, Plant.SowingData];
        new Events(dimensions).PublishToModelAndChildren("PlantSowing", sowing);
        Publish(dimensions, "DoPotentialPlantGrowth");
        foreach (string name in organNames)
            new Events(Organ(name)).PublishToModelAndChildren("PlantSowing", sowing);
    }

    public void ManageOn(DateTime day)
    {
        Clock.StartDate = Clock.EndDate = day;
        Publish(Clock, "Commencing");
        Publish(Tree, "DoManagement");
    }

    public static void Publish(Model target, string eventName) =>
        new Events(target).PublishToModelAndChildren(eventName, [target, EventArgs.Empty]);

    public sealed class ResidueReceiver(string organName) : Model, ISurfaceOrganicMatter
    {
        public double Cover => 0;
        public double MassGrams => massKgPerHa * ((Zone)Parent).Area * 1000;
        public double NitrogenGrams => nKgPerHa * ((Zone)Parent).Area * 1000;
        private double massKgPerHa;
        private double nKgPerHa;

        public void Add(double mass, double n, double p, string type, string name, double fractionStanding = 0,
                        double no3 = -1, double nh4 = -1)
        {
            if (name == organName)
            {
                massKgPerHa += mass;
                nKgPerHa += n;
            }
        }
    }
}
