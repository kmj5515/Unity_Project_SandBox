using System.IO;
using System.Linq;
using Audio;
using MapTool.Core;
using MapTool.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static Demo.Editor.VillageDemoConfig;

namespace Demo.Editor
{
    /// <summary>
    /// 4단계: 데모 씬(바닥, 맵 밖 꾸밈, 맵 루트, 플레이어, 오디오·UI)을 새로 만든다.
    /// 씬 파일이 이미 있으면 아무것도 하지 않는다. 기존 씬 고치기는 개별 메뉴가 한다.
    /// </summary>
    internal static class VillageSceneBuilder
    {
        internal static string GenerateScene(string mapPath, out bool created)
        {
            EnsureFolder(Root + "/Demo");
            string path = ScenePath;
            created = !File.Exists(path);
            if (!created) return path;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var center = new Vector3(MapSize.x * 0.5f, 0f, MapSize.z * 0.5f);

            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.TryGetComponent<Camera>(out var camera))
                {
                    // 플레이어가 없을 때의 전경 구도. PlacePlayer 가 추적 카메라로 바꾼다.
                    camera.transform.position = center + new Vector3(0f, 38f, -46f);
                    camera.transform.LookAt(center + new Vector3(0f, 0f, 2f));
                    camera.farClipPlane = 600f;
                }
                else if (root.TryGetComponent<Light>(out var light))
                {
                    light.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
                    light.shadows = LightShadows.Soft;
                }
            }

            CreateGround(center);
            VillageDecor.RebuildDecor(scene);

            var map = AssetDatabase.LoadAssetAtPath<MapAsset>(mapPath);
            var mapRoot = MapSceneView.CreateRoot(scene, map.name);
            var service = new PlacementService(map.Data, EditorObjectCatalog.LoadAll());
            using (var view = new MapSceneView(service, EditorObjectCatalog.LoadAll(), mapRoot)) view.Sync();
            using (var zones = ZoneBridge.Current?.CreateSceneSync(service, mapRoot)) zones?.Sync();
            using (var spawns = new SpawnSceneSync(service, mapRoot)) spawns.Sync();

            VillagePlayerSetup.PlacePlayer(scene, out _);
            VillageSceneServices.SetupAudio(scene);
            VillageInteriors.Build(scene);
            EditorSceneManager.SaveScene(scene, path);
            return path;
        }

        private static void CreateGround(Vector3 center)
        {
            const float extent = 220f;
            string meshPath = $"{Root}/Demo/Ground.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Ground" };
                mesh.vertices = new[]
                {
                    new Vector3(-extent, 0, -extent), new Vector3(-extent, 0, extent),
                    new Vector3(extent, 0, extent), new Vector3(extent, 0, -extent),
                };
                mesh.uv = Enumerable.Repeat(GrassUv, 4).ToArray();
                mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            var ground = new GameObject("Ground");
            ground.transform.position = center;
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial =
                AssetDatabase.LoadAssetAtPath<Material>(SourceRoot + "/Materials/Color.mat");
            var collider = ground.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, -0.5f, 0f);
            collider.size = new Vector3(extent * 2f, 1f, extent * 2f);
            ground.AddComponent<FootstepSurface>().SetSurface(GrassSurface);
            GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.BatchingStatic);
        }
    }
}
