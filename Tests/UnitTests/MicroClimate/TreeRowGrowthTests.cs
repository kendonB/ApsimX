using System;
using System.Linq;
using APSIM.Core;
using Models.Core;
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
        var (scenario, canopy, _, _) = CreateCrown(green, length: 2);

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
        var (scenario, _, _, photosynthesis) = CreateCrown(green, length);

        scenario.RunEnergyBalance();

        Assert.That(photosynthesis.Value(), Is.EqualTo(grams).Within(1e-8));
    }

    [Test]
    public void LeavesAndWoodShareIncidentLightAndOnlyLeavesSupplyGrowth()
    {
        var (scenario, leaf, wood, photosynthesis) = CreateCrown(green: true, length: 2, includeWood: true);

        scenario.RunEnergyBalance();

        double leafMJ = leaf.RadiationIntercepted;
        double woodMJ = wood.RadiationInterceptedByDead;
        // Each soil surface is 4 m². Across the full crown, sunlight passes through both organs.
        double soilMJ = 4 * scenario.MicroClimate.SurfaceRS.Sum();
        double transmittedPerSquareMetre = 20 * (1 - leaf.CoverTotal) * (1 - wood.CoverTotal);
        Assert.Multiple(() =>
        {
            Assert.That(leafMJ, Is.GreaterThan(0));
            Assert.That(woodMJ, Is.GreaterThan(0));
            Assert.That(leaf.RadiationInterceptedByDead, Is.Zero);
            Assert.That(wood.RadiationIntercepted, Is.Zero);
            Assert.That(leafMJ + woodMJ + soilMJ, Is.EqualTo(160).Within(1e-8), "Total incident energy (MJ)");
            Assert.That(scenario.MicroClimate.SurfaceRS,
                        Is.EqualTo(new[] { transmittedPerSquareMetre, transmittedPerSquareMetre }).Within(1e-8),
                        "Transmission through leaf and wood (MJ/m²)");
            Assert.That(photosynthesis.Value(), Is.EqualTo(2 * leafMJ).Within(1e-8), "Potential dry matter (g)");
        });
    }

    [Test]
    public void TransparentWoodLeavesTheLightAvailableToLeavesAndSoilUnchanged()
    {
        var (scenario, leaf, wood, photosynthesis) = CreateCrown(green: true, length: 2, includeWood: true);
        wood.KDead = 0; // The wood is still present but transmits all incident light.

        scenario.RunEnergyBalance();

        Assert.Multiple(() =>
        {
            Assert.That(wood.RadiationInterceptedByDead, Is.Zero.Within(1e-8), "Wood interception (MJ)");
            Assert.That(leaf.RadiationIntercepted, Is.EqualTo(80).Within(1e-8), "Leaf interception (MJ)");
            Assert.That(scenario.MicroClimate.SurfaceRS, Is.EqualTo(new[] { 10.0, 10.0 }).Within(1e-8));
            Assert.That(photosynthesis.Value(), Is.EqualTo(160).Within(1e-8), "Potential dry matter (g)");
        });
    }

    [Test]
    public void LosingTreeLeavesIncreasesLightInterceptedByAlleyGrassWhileWoodStillInterceptsLight()
    {
        var grass = TreeRowScenario.CreateGreenPasture(out var grassCanopy);
        var (scenario, leaf, wood, _) = CreateCrown(green: true, length: 2, includeWood: true, alleyVegetation: grass);
        scenario.RunEnergyBalance();
        double shadedGrassMJ = grassCanopy.RadiationIntercepted;
        Assert.That(leaf.RadiationIntercepted, Is.Positive, "Leaf interception before leaf fall (MJ)");
        Assert.That(shadedGrassMJ, Is.Positive, "Grass interception before leaf fall (MJ)");

        // Apply leaf fall to the same orchard, holding incident radiation, wood and grass cover fixed.
        leaf.LAI = 0;
        scenario.RunDailyEnergyArbitration();

        Assert.Multiple(() =>
        {
            Assert.That(leaf.RadiationIntercepted, Is.Zero.Within(1e-8), "Leaf interception after leaf fall (MJ)");
            Assert.That(wood.RadiationInterceptedByDead, Is.Positive, "Wood interception after leaf fall (MJ)");
            Assert.That(grassCanopy.RadiationIntercepted, Is.GreaterThan(shadedGrassMJ),
                        "Alley grass should receive more light after leaf fall");
        });
    }

    private static (TreeRowScenario, EnergyBalance, EnergyBalance, RUEModel) CreateCrown(
        bool green, double length, bool includeWood = false, IModel alleyVegetation = null)
    {
        // Keep the STRUM Leaf.Canopy and Leaf.Photosynthesis models and their configured radiation reference.
        var tree = (Plant)Resource.Instance.GetModel("STRUM");
        var leaf = tree.Children.Single(child => child.Name == "Leaf");
        var canopy = leaf.Children.OfType<EnergyBalance>().Single();
        var photosynthesis = leaf.Children.OfType<RUEModel>().Single();
        tree.Children.RemoveAll(child => child != leaf && !(includeWood && child.Name == "Wood"));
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

        EnergyBalance woodCanopy = null;
        if (includeWood)
        {
            var wood = tree.Children.Single(child => child.Name == "Wood");
            woodCanopy = wood.Children.OfType<EnergyBalance>().Single();
            wood.Children = [woodCanopy];
            // STRUM wood extends from the ground to the top of the tree, including the leafy crown.
            woodCanopy.Height = woodCanopy.Depth = canopy.Height;
            woodCanopy.Width = canopy.Width;
            woodCanopy.LAIDead = woodCanopy.Children.OfType<Constant>().Single(f => f.Name == "DeadAreaIndex").Value();
            woodCanopy.KDead = woodCanopy.Children.OfType<Constant>().Single(f => f.Name == "DeadExtinctionCoefficient").Value();
        }

        var scenario = new TreeRowScenario(2, 2, tree, alleyVegetation, length: length);
        return (scenario, canopy, woodCanopy, photosynthesis);
    }
}
