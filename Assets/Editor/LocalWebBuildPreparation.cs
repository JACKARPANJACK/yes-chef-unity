#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace YesChef.Editor
{
    public static class LocalWebBuildPreparation
    {
        public static void PreserveRuntimeShadersAndBuild()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets.Length == 0)
                throw new InvalidOperationException("Cannot read GraphicsSettings.asset.");
            var settings = new SerializedObject(assets[0]);
            var included = settings.FindProperty("m_AlwaysIncludedShaders");
            if (included == null || !included.isArray)
                throw new InvalidOperationException("Cannot find Always Included Shaders settings.");
            foreach (var name in new[] { "Standard", "Unlit/Transparent", "Sprites/Default", "Particles/Standard Unlit" })
            {
                var shader = Shader.Find(name);
                if (shader == null)
                    throw new InvalidOperationException("Runtime shader missing in editor: " + name);
                var exists = false;
                for (var i = 0; i < included.arraySize; ++i)
                    if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader) { exists = true; break; }
                if (!exists)
                {
                    var index = included.arraySize;
                    included.InsertArrayElementAtIndex(index);
                    included.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                }
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(shader, out string guid, out long id);
                Debug.Log($"YES_CHEF_BUILD_SHADER {name} {guid} {id} added={!exists}");
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(assets[0]);
            AssetDatabase.SaveAssets();
            ProjectSetup.BuildWebGL();
        }
    }
}
#endif