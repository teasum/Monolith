using System.Numerics;
using Content.Client._Forge.RadarHull;
using Content.Shared._Forge.RadarHull;
using Content.Shared.Shuttles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Forge.RadarHull;

[TestFixture]
public sealed class RadarHullIntegrationTest
{
    [Test]
    public async Task ShuttleHullMapReplicatesAndBuildsClientMesh()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;

        NetEntity netGrid = default;

        await server.WaitPost(() =>
        {
            var mapSys = server.System<SharedMapSystem>();
            var entMan = server.EntMan;
            var tileDefs = server.ResolveDependency<ITileDefinitionManager>();

            mapSys.CreateMap(out var mapId);
            var grid = mapSys.CreateGridEntity(mapId);
            entMan.EnsureComponent<ShuttleComponent>(grid.Owner);
            entMan.EnsureComponent<IFFComponent>(grid.Owner);

            var plating = new Tile(tileDefs["Plating"].TileId);
            for (var y = 0; y < 8; y++)
            {
                for (var x = 0; x < 6; x++)
                {
                    mapSys.SetTile(grid.Owner, grid.Comp, new Vector2i(x, y), plating);
                }
            }

            // Spawn a thruster and an explicit reactor feature on the grid
            entMan.SpawnEntity("Thruster", new EntityCoordinates(grid.Owner, new Vector2(2.5f, 0.5f)));
            var reactor = entMan.SpawnEntity(null, new EntityCoordinates(grid.Owner, new Vector2(2.5f, 3.5f)));
            entMan.System<SharedTransformSystem>().AnchorEntity(reactor);
            var feat = entMan.AddComponent<RadarHullFeatureComponent>(reactor);
            feat.Kind = RadarHullCellKind.Reactor;

            // Move the connected player onto this grid so PVS delivers the grid
            var playerEnt = pair.Player?.AttachedEntity;
            if (playerEnt != null)
            {
                entMan.System<SharedTransformSystem>().SetCoordinates(playerEnt.Value, new EntityCoordinates(grid.Owner, new Vector2(1.5f, 1.5f)));
            }

            netGrid = entMan.GetNetEntity(grid.Owner);
        });

        // Advance simulation enough for discovery (1s) + scan throttle (0.75s) + replication
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var gridUid = server.EntMan.GetEntity(netGrid);
            Assert.That(server.EntMan.TryGetComponent<ForgeRadarHullMapComponent>(gridUid, out var serverMap), Is.True,
                "Server should attach ForgeRadarHullMapComponent to eligible shuttle grids.");
            Assert.That(serverMap!.Width, Is.EqualTo(6));
            Assert.That(serverMap.Height, Is.EqualTo(8));
            Assert.That(serverMap.RleData, Is.Not.Empty);
            Assert.That(serverMap.Version, Is.GreaterThan(0));
        });

        await client.WaitAssertion(() =>
        {
            var gridUid = client.EntMan.GetEntity(netGrid);
            Assert.That(client.EntMan.TryGetComponent<MapGridComponent>(gridUid, out var clientGrid), Is.True);
            Assert.That(client.EntMan.TryGetComponent<ForgeRadarHullMapComponent>(gridUid, out var clientMap), Is.True,
                "ForgeRadarHullMapComponent must replicate to client.");
            Assert.That(clientMap!.Width, Is.EqualTo(6));
            Assert.That(clientMap.Height, Is.EqualTo(8));
            Assert.That(clientMap.RleData, Is.Not.Empty);

            var renderSys = client.System<RadarHullRenderSystem>();
            Assert.That(renderSys.RenderMode, Is.EqualTo(RadarHullRenderMode.Full));
            Assert.That(renderSys.MinScale, Is.LessThanOrEqualTo(0.25f));
            Assert.That(renderSys.Theme, Is.Not.Null, "Default RadarHullThemePrototype must load on client.");
            Assert.That(renderSys.AtlasTexture, Is.Not.Null, "Radar hull atlas TextureResource must load on client.");

            var ok = renderSys.TryGetMesh((gridUid, clientGrid!), out var mesh);
            Assert.That(ok, Is.True, "TryGetMesh must succeed on client for replicated shuttle.");
            Assert.That(mesh.FullVertices.Length, Is.GreaterThan(0));
            Assert.That(mesh.SimplifiedModuleVertices.Length, Is.GreaterThan(0));
        });

        await pair.CleanReturnAsync();
    }
}
