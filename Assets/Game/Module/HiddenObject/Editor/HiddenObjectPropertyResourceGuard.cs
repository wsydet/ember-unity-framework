using System.Globalization;
using UnityEditor;

namespace Game.HiddenObject.Editor
{
    [InitializeOnLoad]
    internal static class HiddenObjectPropertyResourceGuard
    {
        static HiddenObjectPropertyResourceGuard()
        {
            HiddenObjectPropertyResources.SignatureProvider=sprite=>
            {
                string path=AssetDatabase.GetAssetPath(sprite);
                if(string.IsNullOrEmpty(path))return HiddenObjectPropertyResources.NativeSignature(sprite);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long local);
                return guid+":"+local.ToString(CultureInfo.InvariantCulture)+":"+AssetDatabase.GetAssetDependencyHash(path)+":"+HiddenObjectPropertyResources.NativeSignature(sprite);
            };
        }
    }
}
