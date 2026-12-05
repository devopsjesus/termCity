using Godot;

namespace TermCity.GodotApp;

public partial class PerspectiveCity
{
    internal readonly record struct PreparationTimings(double Ground, double Borders, double Textures,
        double Objects, double Buildings, double Encoding, double Uploads, long GroundNativeBytes,
        int Snapshots, double SnapshotMilliseconds, int GroundStampsComputed, int GroundStampsReused,
        double CameraWait, double ObjectWait, double PathWait, double JumpWait);
    private double _groundPreparationMilliseconds, _borderPreparationMilliseconds, _texturePreparationMilliseconds;
    private double _objectEmissionMilliseconds, _buildingEmissionMilliseconds, _objectEncodingMilliseconds, _objectUploadMilliseconds;
    private int _groundSnapshotsCaptured;
    private double _groundSnapshotMilliseconds;
    private double _cameraReadinessMilliseconds, _objectReadinessMilliseconds, _pathReadinessMilliseconds, _jumpReadinessMilliseconds;
    internal PreparationTimings PreparationProfile => new(_groundPreparationMilliseconds, _borderPreparationMilliseconds,
        _texturePreparationMilliseconds, _objectEmissionMilliseconds, _buildingEmissionMilliseconds,
        _objectEncodingMilliseconds, _objectUploadMilliseconds, GroundUploadBytes, _groundSnapshotsCaptured, _groundSnapshotMilliseconds,
        GroundDependencyStampsComputed, GroundDependencyStampsReused,
        _cameraReadinessMilliseconds, _objectReadinessMilliseconds, _pathReadinessMilliseconds, _jumpReadinessMilliseconds);
    internal string PreparationPendingDescription => $"ground={GroundVisiblePending} paths={RequiredPathWorkPending} " +
        $"path-background={PathWorkPending} path-ground={_groundPathsPending} path-worker={_pathMeshTask is not null} " +
        $"path-upload={_pathUpload is not null} path-published={FootpathMeshesPublished} " +
        $"camera={_cameraGeometryPending} objects={ObjectStreamingPending} requests={_objectRequests.Count} " +
        $"preparing={_preparingObject?.Key} upload={_uploadingObject?.Key} encodings={_objectEncodings.Count}";
    internal bool VisibleTerrainReady => !GroundVisiblePending;
    internal bool PathPresentationReady => !RequiredPathWorkPending;
    internal bool CameraPresentationReady => !_cameraGeometryPending;

    internal void PrintRenderNodeProfile(string label, double zoom) =>
        GD.Print($"TERMCITY_RENDER_NODES experiment={label} zoom={zoom} total={SceneObjectCount} active={ActiveSceneObjectCount} " +
            $"world={_world.GetChildCount()} static={_retainedSolids.GetChildCount()} objects={_streamedSolids.GetChildCount()} " +
            $"paths={_paths.GetChildCount()} indicators={_indicators.GetChildCount()} forts={_fortifications.GetChildCount()} " +
            $"actors={_siegeActors.GetChildCount()} ground={GroundRenderNodeCount} " +
            $"object-pools={_objectPools.Count} object-mounted={_objectPools.Values.Count(pool => pool.Node is not null)} " +
            $"object-nodes-released={ObjectSceneNodesReleased} roof-pages={_objectRoofPages.Count} ground-chunks={_groundNodes.Count} " +
            $"ground-resident-meshes={_roadChunks.Count} ground-nodes-released={GroundNodesReleased}");

    internal void PrintPreparationProfile(string label, double zoom, PreparationTimings before)
    {
        var after = PreparationProfile;
        GD.Print($"TERMCITY_PREPARATION_PROFILE experiment={label} zoom={zoom} " +
            $"overview-lod={_overviewLodActive} " +
            $"ground={after.Ground - before.Ground:0.0}ms borders={after.Borders - before.Borders:0.0}ms " +
            $"textures={after.Textures - before.Textures:0.0}ms objects={after.Objects - before.Objects:0.0}ms " +
            $"buildings={after.Buildings - before.Buildings:0.0}ms encoding={after.Encoding - before.Encoding:0.0}ms " +
            $"object-uploads={after.Uploads - before.Uploads:0.0}ms ground-native-bytes={after.GroundNativeBytes - before.GroundNativeBytes} " +
            $"snapshots={after.Snapshots - before.Snapshots} snapshot-host={after.SnapshotMilliseconds - before.SnapshotMilliseconds:0.0}ms " +
            $"ground-stamps={after.GroundStampsComputed - before.GroundStampsComputed} ground-stamp-reuse={after.GroundStampsReused - before.GroundStampsReused} " +
            $"camera-wait={after.CameraWait - before.CameraWait:0.0}ms objects-wait={after.ObjectWait - before.ObjectWait:0.0}ms " +
            $"paths-wait={after.PathWait - before.PathWait:0.0}ms jump-wait={after.JumpWait - before.JumpWait:0.0}ms");
    }
}
