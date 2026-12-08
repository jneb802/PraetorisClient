// Run with: unity command eval_file --project-path <Valheim rip project> --file build.cs
// Order: copy SightEngine.fbx to Assets/WarpProjects/Praetoris/SightEngine/, then import.cs, prefab.cs, build.cs.
// The bundle has no dependencies, so the shared bundle names of the rip project do not matter.
// The output folder name must differ from the bundle name: Unity names the manifest bundle after the folder.
string outDir = "Temp/praetoris_sightengine_build";
System.IO.Directory.CreateDirectory(outDir);
UnityEditor.AssetBundleBuild build = new UnityEditor.AssetBundleBuild();
build.assetBundleName = "praetoris_sightengine";
build.assetNames = new string[] { "Assets/WarpProjects/Praetoris/SightEngine/piece_praetoris_sightengine.prefab" };
UnityEngine.AssetBundleManifest manifest = UnityEditor.BuildPipeline.BuildAssetBundles(outDir, new UnityEditor.AssetBundleBuild[] { build }, UnityEditor.BuildAssetBundleOptions.None, UnityEditor.BuildTarget.StandaloneWindows);
if (manifest == null) return "build failed";
return "bundles=" + string.Join(",", manifest.GetAllAssetBundles()) + " deps=" + string.Join(",", manifest.GetAllDependencies("praetoris_sightengine")) + " active=" + UnityEditor.EditorUserBuildSettings.activeBuildTarget;
