#if UNITY_EDITOR
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace ClashOfKingdoms.Tests
{
public class ForgeModelImportTests
{
    [Test]
    public void AllReferenceModelsInstantiateWithMeshesAndMaterials()
    {
        const string folder="Assets/Art/ForgeUnits/Models";
        var sources=Directory.GetFiles("SourceArt/ForgeUnits/Models","*.glb");
        Assert.AreEqual(43,sources.Length);
        foreach (var source in sources)
        {
            var path=folder+"/"+Path.GetFileName(source);
            Assert.IsTrue(File.ReadAllBytes(source).SequenceEqual(File.ReadAllBytes(path)),path);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.IsNotNull(prefab,path);
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var mesh=instance.GetComponentInChildren<MeshFilter>().sharedMesh;
                Assert.Greater(mesh.vertexCount,0,path);
                Assert.IsTrue(mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color),path);
                var material=instance.GetComponentInChildren<MeshRenderer>().sharedMaterial;
                Assert.IsNotNull(material,path);
                Assert.IsTrue(material.shader.isSupported,path);
                Assert.AreNotEqual("Hidden/InternalErrorShader",material.shader.name,path);
            }
            finally { Object.DestroyImmediate(instance); }
        }
    }
}
}
#endif
