using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Campus.Editor
{
    public class QuestShaderStripping : IPreprocessShaders
    {
        public int callbackOrder => 1000;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            // This project only renders with URP Forward. glTF shader graphs also
            // contain Built-in RP passes, which would otherwise compile thousands of unused variants.
            if (snippet.passName.StartsWith("BuiltIn") || snippet.passName.Contains("GBuffer") ||
                snippet.passName.Contains("MotionVectors"))
            {
                variants.Clear();
                return;
            }
            // URP owns lighting keyword stripping. Removing those variants here can
            // discard the exact forward pass selected by a quality level at runtime.
            string[] unused = {"DEBUG_DISPLAY", "_DBUFFER_MRT1", "_DBUFFER_MRT2", "_DBUFFER_MRT3"};
            for (int i = variants.Count - 1; i >= 0; i--)
            {
                foreach (string name in unused)
                {
                    if (!variants[i].shaderKeywordSet.IsEnabled(new ShaderKeyword(shader, name))) continue;
                    variants.RemoveAt(i);
                    break;
                }
            }
        }
    }
}
