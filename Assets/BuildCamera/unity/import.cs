string dir = "Assets/WarpProjects/Praetoris/SightEngine";
string fbx = dir + "/SightEngine.fbx";
UnityEditor.AssetDatabase.DeleteAsset(dir + "/JVLmock_dvergr_metal.mat");
UnityEditor.AssetDatabase.Refresh();
UnityEditor.AssetDatabase.ImportAsset(fbx, UnityEditor.ImportAssetOptions.ForceUpdate);
System.Collections.Generic.Dictionary<string, string> map = new System.Collections.Generic.Dictionary<string, string> {
  {"blackmarble","blackmarble"},{"stone_grey","stone_mat"},{"copper","dvergr_copper"},{"brass","bronze"},{"iron_dvergr","iron"},
  {"wood_dvergr","DvergrTownPieces_Mat"},{"socket_dark","iron"},{"eye_glow","greydwarfeyemat"},{"lens_glass","greydwarfeyemat"},{"core_glow","surtlingcore"}};
System.Collections.Generic.Dictionary<string, UnityEngine.Color> tint = new System.Collections.Generic.Dictionary<string, UnityEngine.Color> {
  {"blackmarble",new UnityEngine.Color(.17f,.18f,.22f)},{"stone_mat",new UnityEngine.Color(.45f,.5f,.55f)},{"dvergr_copper",new UnityEngine.Color(.72f,.45f,.23f)},{"bronze",new UnityEngine.Color(.79f,.63f,.3f)},
  {"iron",new UnityEngine.Color(.22f,.28f,.24f)},{"DvergrTownPieces_Mat",new UnityEngine.Color(.42f,.29f,.18f)},{"greydwarfeyemat",new UnityEngine.Color(.5f,.3f,1f)},{"surtlingcore",new UnityEngine.Color(1f,.48f,.16f)}};
UnityEditor.ModelImporter imp = (UnityEditor.ModelImporter)UnityEditor.AssetImporter.GetAtPath(fbx);
imp.materialImportMode = UnityEditor.ModelImporterMaterialImportMode.ImportStandard;
imp.importCameras = false; imp.importLights = false; imp.importAnimation = false; imp.animationType = UnityEditor.ModelImporterAnimationType.None;
System.Text.StringBuilder log = new System.Text.StringBuilder();
foreach (System.Collections.Generic.KeyValuePair<string, string> kv in map)
{
    string path = dir + "/JVLmock_" + kv.Value + ".mat";
    UnityEngine.Material mat = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(path);
    if (mat == null)
    {
        mat = new UnityEngine.Material(UnityEngine.Shader.Find("Standard"));
        mat.color = tint[kv.Value];
        UnityEditor.AssetDatabase.CreateAsset(mat, path);
    }
    imp.AddRemap(new UnityEditor.AssetImporter.SourceAssetIdentifier(typeof(UnityEngine.Material), kv.Key), mat);
}
imp.SaveAndReimport();
UnityEngine.GameObject model = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(fbx);
foreach (UnityEngine.Transform t in model.GetComponentsInChildren<UnityEngine.Transform>(true))
{
    UnityEngine.MeshFilter mf = t.GetComponent<UnityEngine.MeshFilter>();
    UnityEngine.MeshRenderer mr = t.GetComponent<UnityEngine.MeshRenderer>();
    log.Append(t.name + " pos=" + t.position.ToString("F3") + " rot=" + t.eulerAngles.ToString("F1") + " scale=" + t.lossyScale.ToString("F2"));
    if (mf != null) log.Append(" bounds=" + mr.bounds.center.ToString("F2") + "/" + mr.bounds.size.ToString("F2") + " mats=" + string.Join(",", System.Linq.Enumerable.Select(mr.sharedMaterials, m => m == null ? "null" : m.name)));
    log.Append("\n");
}
return log.ToString();
