string dir = "Assets/WarpProjects/Praetoris/SightEngine";
string prefabPath = dir + "/piece_praetoris_sightengine.prefab";
int pieceLayer = UnityEngine.LayerMask.NameToLayer("piece");
UnityEngine.GameObject root = new UnityEngine.GameObject("piece_praetoris_sightengine");
root.layer = pieceLayer;
UnityEngine.GameObject model = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(dir + "/SightEngine.fbx"));
UnityEditor.PrefabUtility.UnpackPrefabInstance(model, UnityEditor.PrefabUnpackMode.Completely, UnityEditor.InteractionMode.AutomatedAction);
model.name = "new";
model.transform.SetParent(root.transform, false);
foreach (UnityEngine.Transform t in model.GetComponentsInChildren<UnityEngine.Transform>(true)) t.gameObject.layer = pieceLayer;
foreach (string hidden in new string[] { "SM_SightEngine_Core_1", "SM_SightEngine_Core_2", "SM_SightEngine_Core_3", "SM_SightEngine_FuelGlow" })
    model.transform.Find(hidden).gameObject.SetActive(false);

System.Func<string, UnityEngine.Vector3, UnityEngine.Vector3, UnityEngine.Transform, UnityEngine.GameObject> box = (name, center, size, parent) =>
{
    UnityEngine.GameObject go = new UnityEngine.GameObject(name);
    go.layer = pieceLayer;
    go.transform.SetParent(parent, false);
    go.transform.localPosition = center;
    UnityEngine.BoxCollider c = go.AddComponent<UnityEngine.BoxCollider>();
    c.size = size;
    return go;
};
UnityEngine.GameObject colliders = new UnityEngine.GameObject("colliders");
colliders.layer = pieceLayer;
colliders.transform.SetParent(root.transform, false);
box("col_base", new UnityEngine.Vector3(0f, 0.14f, 0f), new UnityEngine.Vector3(1.6f, 0.28f, 1.6f), colliders.transform);
box("col_body_low", new UnityEngine.Vector3(0f, 0.6f, 0f), new UnityEngine.Vector3(1.15f, 0.64f, 1.15f), colliders.transform);
box("col_body_high", new UnityEngine.Vector3(0f, 1.1f, 0f), new UnityEngine.Vector3(0.85f, 0.5f, 0.85f), colliders.transform);
box("col_head", new UnityEngine.Vector3(0f, 1.78f, 0f), new UnityEngine.Vector3(0.8f, 0.8f, 0.3f), colliders.transform);
// Interaction targets: the mod adds its Hoverable/Interactable components to these by name.
box("FuelInteract", new UnityEngine.Vector3(0f, 0.5f, 0.72f), new UnityEngine.Vector3(0.56f, 0.5f, 0.5f), root.transform);
UnityEngine.GameObject core = box("CoreInteract", new UnityEngine.Vector3(0f, 1.011f, 0.5f), new UnityEngine.Vector3(0.8f, 0.3f, 0.16f), root.transform);
core.transform.localRotation = UnityEngine.Quaternion.Euler(335.4f, 0f, 0f);

UnityEngine.Vector3[] snaps = { new UnityEngine.Vector3(0f, 0f, 0f), new UnityEngine.Vector3(1f, 0f, 0f), new UnityEngine.Vector3(-1f, 0f, 0f), new UnityEngine.Vector3(0f, 0f, 1f), new UnityEngine.Vector3(0f, 0f, -1f) };
foreach (UnityEngine.Vector3 p in snaps)
{
    UnityEngine.GameObject s = new UnityEngine.GameObject("_snappoint");
    s.tag = "snappoint";
    s.layer = pieceLayer;
    s.transform.SetParent(root.transform, false);
    s.transform.localPosition = p;
    s.SetActive(false);
}

ZNetView view = root.AddComponent<ZNetView>();
view.m_persistent = true;
view.m_type = ZDO.ObjectType.Default;
Piece piece = root.AddComponent<Piece>();
piece.m_name = "$piece_praetoris_sightengine";
piece.m_description = "$piece_praetoris_sightengine_desc";
piece.m_groundPiece = false;
piece.m_groundOnly = false;
piece.m_canBeRemoved = true;
piece.m_clipEverything = false;
WearNTear wear = root.AddComponent<WearNTear>();
wear.m_new = model;
// The piece has one look. The game reads all three fields, so each one points to the same object.
wear.m_worn = model;
wear.m_broken = model;
wear.m_materialType = WearNTear.MaterialType.Marble;
wear.m_health = 1500f;
wear.m_noRoofWear = true;
wear.m_noSupportWear = true;
wear.m_supports = false;

UnityEngine.GameObject saved = UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
UnityEngine.Object.DestroyImmediate(root);
UnityEditor.AssetImporter.GetAtPath(prefabPath).SetAssetBundleNameAndVariant("praetoris_sightengine", "");
UnityEditor.AssetDatabase.SaveAssets();
return "saved=" + (saved != null) + " bundleAssets=" + string.Join(",", UnityEditor.AssetDatabase.GetAssetPathsFromAssetBundle("praetoris_sightengine")) + " deps=" + string.Join(",", UnityEditor.AssetDatabase.GetDependencies(prefabPath, true));
