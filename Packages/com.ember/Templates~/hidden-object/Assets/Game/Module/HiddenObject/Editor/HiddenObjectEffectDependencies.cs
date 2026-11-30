using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Ember.Basic;
using UnityEditor;
using UnityEngine;

namespace Game.HiddenObject.Editor
{
    [InitializeOnLoad]
    internal static class HiddenObjectEffectDependencies
    {
        [Serializable] private sealed class Reference { public UnityEngine.Object value; }
        [Serializable] private sealed class StableReference { public string value; }
        static HiddenObjectEffectDependencies(){HiddenObjectEffects.DependencySignature=Signature;}
        private static string StableId(UnityEngine.Object value)
            =>AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long localId)?guid+":"+localId:"unpersisted:"+value.GetType().FullName+":"+value.name;
        private static string Encoded(string value)
        {var json=JsonUtility.ToJson(new StableReference{value=value});int colon=json.IndexOf(':');return json.Substring(colon+1,json.Length-colon-2);}
        private static string CanonicalMemory(UnityEngine.Object value,Queue<UnityEngine.Object> references)
        {
            string memory=EditorJsonUtility.ToJson(value);
            using(var so=new SerializedObject(value))
            {
                var it=so.GetIterator();while(it.Next(true))if(it.propertyType==SerializedPropertyType.ObjectReference&&it.objectReferenceValue!=null)
                {
                    var child=it.objectReferenceValue;var wrapper=JsonUtility.ToJson(new Reference{value=child});
                    int colon=wrapper.IndexOf(':');var marker=wrapper.Substring(colon+1,wrapper.Length-colon-2);
                    memory=memory.Replace(marker,Encoded(StableId(child)));
                    if(child is ScriptableObject or Material or AnimationClip)references.Enqueue(child);
                }
            }
            return memory;
        }
        internal static string Signature(HiddenObjectItemEffectDefinition definition)
        {
            if(definition==null)return "missing";
            var builder=new StringBuilder(definition.GetType().AssemblyQualifiedName);var pending=new Queue<UnityEngine.Object>();var visited=new HashSet<UnityEngine.Object>();pending.Enqueue(definition);
            while(pending.Count>0)
            {
                var current=pending.Dequeue();if(current==null||!visited.Add(current))continue;
                if(visited.Count>128)throw new InvalidOperationException("EffectDependencyGraphBudgetExceeded: 最多128份序列化内存依赖");
                builder.Append('|').Append(StableId(current)).Append('|').Append(CanonicalMemory(current,pending));
            }
            string path=AssetDatabase.GetAssetPath(definition);
            if(!string.IsNullOrEmpty(path))foreach(string dep in AssetDatabase.GetDependencies(path,true).OrderBy(s=>s,StringComparer.Ordinal))
            {
                builder.Append('|').Append(dep).Append('|').Append(AssetDatabase.AssetPathToGUID(dep));
                if(File.Exists(dep)){using var sha=System.Security.Cryptography.SHA256.Create();builder.Append(Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(dep))));}
                if(File.Exists(dep+".meta"))builder.Append(File.ReadAllText(dep+".meta"));
            }
            return CryptographyUtils.GetMD5(builder.ToString());
        }
    }
}
