using TermCity.GodotApp;

namespace TermCity.Tests;

public class BuildingMeshOptionsTests
{
    [Fact]
    public void BakedMeshesAreOffByDefaultAndRequireRendererDiagnostics()
    {
        Assert.False(GodotOptions.Parse([]).BakedBuildingMeshes);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--baked-building-meshes"]));
        Assert.True(GodotOptions.Parse(["--perspective-performance-test", "--baked-building-meshes"]).BakedBuildingMeshes);
        Assert.True(GodotOptions.Parse(["--building-mesh-smoke-test"]).BuildingMeshSmokeTest);
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--building-mesh-smoke-test", "--load", "/tmp/test.json"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--building-mesh-smoke-test", "--interface-smoke-test"]));
        Assert.Throws<ArgumentException>(() => GodotOptions.Parse(["--building-mesh-smoke-test", "--size", "192x160"]));
    }
}
