using System;
using System.Linq;
using APSIM.Core;
using Models.Functions;
using Models.Functions.SupplyFunctions;
using Models.PMF;
using NUnit.Framework;

namespace UnitTests.MicroClimateTests;

[TestFixture]
public class TreeRowGrowthTests
{
    [TestCase(true, 80, 0)]
    [TestCase(false, 0, 80)]
    public void FullWidthCrownPartitionsLightBetweenGreenAndDeadMaterial(bool green, double greenMJ, double deadMJ)
    {
        var (scenario, canopy, _) = CreateCrown(green, length: 2);

        scenario.RunEnergyBalance();

        // 8 m² at 20 MJ/m², with half intercepted by the crown.
        Assert.Multiple(() =>
        {
            Assert.That(canopy.LightProfile.Sum(layer => layer.AmountOnGreen), Is.EqualTo(greenMJ).Within(1e-8));
            Assert.That(canopy.LightProfile.Sum(layer => layer.AmountOnDead), Is.EqualTo(deadMJ).Within(1e-8));
            Assert.That(scenario.MicroClimate.SurfaceRS, Is.EqualTo(new[] { 10.0, 10.0 }).Within(1e-8));
        });
    }

    [TestCase(true, 2, 160)]
    [TestCase(true, 4, 320)]
    [TestCase(false, 2, 0)]
    public void StrumPotentialDryMatterSupplyUsesTheGreenLightInTheTreeCell(bool green, double length, double grams)
    {
        var (scenario, _, photosynthesis) = CreateCrown(green, length);

        scenario.RunEnergyBalance();

        Assert.That(photosynthesis.Value(), Is.EqualTo(grams).Within(1e-8));
    }

    private static (TreeRowScenario, EnergyBalance, RUEModel) CreateCrown(bool green, double length)
    {
        // Keep the STRUM Leaf.Canopy and Leaf.Photosynthesis models and their configured radiation reference.
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var leaf = tree.Children.Single(child => child.Name == "Leaf");
        var canopy = leaf.Children.OfType<EnergyBalance>().Single();
        var photosynthesis = leaf.Children.OfType<RUEModel>().Single();
        tree.Children = [leaf];
        leaf.Children = [canopy, photosynthesis];

        // Unit leaf area and an extinction coefficient of ln(2) give 50% cover for either material.
        canopy.Height = 4000;
        canopy.Depth = 2000;
        canopy.Width = 4000;
        canopy.LAI = green ? 1 : 0;
        canopy.LAIDead = green ? 0 : 1;
        canopy.KDead = Math.Log(2);
        canopy.R50 = 100;
        canopy.Children =
        [
            new Constant("GreenExtinctionCoefficient", Math.Log(2)),
            new Constant("StomatalConductanceCO2Modifier", 1)
        ];

        photosynthesis.Children.RemoveAll(child => child.Name != "RadnInt");
        photosynthesis.Children.Add(new Constant("RUE", 2));
        foreach (string stress in new[] { "FT", "FN", "FVPD", "FW", "FCO2" })
            photosynthesis.Children.Add(new Constant(stress, 1));

        var scenario = new TreeRowScenario(2, 2, tree, alleyVegetation: null, length: length);
        return (scenario, canopy, photosynthesis);
    }
}
