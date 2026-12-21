using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;

namespace UmbraReach.Editor
{
    /// <summary>
    /// Installs Unity's official glTFast package (com.unity.cloud.gltfast) cleanly via
    /// the PackageManager Client API so Unity imports scene1.glb, scene1_eclipse.glb, and props/*.glb.
    /// </summary>
    public static class UmbraReachPackageInstaller
    {
        private const string GltfFastPackageId = "com.unity.cloud.gltfast";
        private static AddRequest _addRequest;
        private static bool _exitOnFinish;

        [MenuItem("Umbra Reach/1. Install glTFast Package", false, 10)]
        public static void InstallGltfFastMenu()
        {
            StartInstall(false);
        }

        // Headless batchmode entry point: -executeMethod UmbraReach.Editor.UmbraReachPackageInstaller.InstallHeadless (NO -quit)
        public static void InstallHeadless()
        {
            StartInstall(true);
        }

        private static void StartInstall(bool exitAfter)
        {
            if (_addRequest != null && !_addRequest.IsCompleted)
            {
                Debug.Log("[UmbraReach] glTFast installation is already in progress...");
                return;
            }

            _exitOnFinish = exitAfter;
            Debug.Log($"[UmbraReach] Installing {GltfFastPackageId} via Unity Package Manager...");
            _addRequest = Client.Add(GltfFastPackageId);
            EditorApplication.update += PollRequest;
        }

        private static void PollRequest()
        {
            if (_addRequest == null || !_addRequest.IsCompleted) return;
            EditorApplication.update -= PollRequest;

            if (_addRequest.Status == StatusCode.Success)
            {
                Debug.Log($"[UmbraReach] Installed {_addRequest.Result.name}@{_addRequest.Result.version}. Reimporting GLB models...");
                AssetDatabase.ImportAsset("Assets/Models/UmbraReach", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
                AssetDatabase.Refresh();
                Debug.Log("[UmbraReach] GLB assets reimported! Now run Tools > Umbra Reach > 2. Build All Scenes.");
                if (_exitOnFinish) EditorApplication.Exit(0);
            }
            else
            {
                Debug.LogError($"[UmbraReach] Failed to install {GltfFastPackageId}: {_addRequest.Error?.message}");
                if (_exitOnFinish) EditorApplication.Exit(1);
            }
        }
    }
}
