using System.IO;
using UnityEditor;
using UnityEngine;

namespace SignalLost.EditorTools
{
    /// <summary>
    /// Wall-mounted picture frames for the five team portraits (Assets/_Project/Art/Portraits/Portrait_1..5). Each frame is a dark
    /// wooden border, a mat and a photo quad built from primitives, sized to the photo's aspect ratio, with no colliders so it can
    /// never block the player. Place() puts one on a wall at a point, facing the room.
    /// </summary>
    public static class PortraitFrameBuilder
    {
        const string Folder = "Assets/_Project/Art/Portraits";
        const float PictureHeight = 0.75f;
        const float MaxPictureWidth = 0.95f;
        const float Border = 0.055f;
        const float FrameDepth = 0.05f;

        static readonly string[] Files = { "Portrait_1.jpg", "Portrait_2.jpg", "Portrait_3.jpg", "Portrait_4.jpg", "Portrait_5.png" };

        public static string FileFor(int index) => $"{Folder}/{Files[index]}";

        /// <summary>Makes sure the photo imports as a normal 1K color texture.</summary>
        public static Texture2D PreparePhoto(int index)
        {
            string path = FileFor(index);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.maxTextureSize != 1024 || importer.textureType != TextureImporterType.Default || !importer.sRGBTexture || importer.npotScale != TextureImporterNPOTScale.None))
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.maxTextureSize = 1024;
                importer.npotScale = TextureImporterNPOTScale.None;   // keep each photo's own proportions instead of squashing it to a power of two
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.anisoLevel = 4;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Material PhotoMaterial(int index, Texture2D photo)
        {
            string path = $"{Folder}/Portrait_{index + 1}_Photo.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", photo);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.35f);
            mat.SetFloat("_Metallic", 0f);
            // A faint glow of the photo itself, so it still reads in the dark bunkers
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", photo);
            mat.SetColor("_EmissionColor", new Color(0.3f, 0.3f, 0.3f));
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material SolidMaterial(string name, Color color, float smoothness)
        {
            string path = $"{Folder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Builds one framed portrait. position is the point on the wall surface where the frame is centered; normal points out of
        /// the wall into the room. scale shrinks the whole frame where wall space is tight. Returns the frame's root.
        /// </summary>
        public static GameObject Place(Transform parent, int index, Vector3 position, Vector3 normal, float scale = 1f)
        {
            var photo = PreparePhoto(index);
            if (photo == null) return null;
            var wood = SolidMaterial("Portrait_FrameWood", new Color(0.16f, 0.1f, 0.06f), 0.45f);
            var matBoard = SolidMaterial("Portrait_Mat", new Color(0.82f, 0.8f, 0.74f), 0.1f);
            var photoMat = PhotoMaterial(index, photo);

            float aspect = (float)photo.width / photo.height;
            float h = PictureHeight;
            float w = Mathf.Min(MaxPictureWidth, h * aspect);
            h = w / aspect;                                   // keep the proportions if the width was capped
            const float matWidth = 0.04f;

            var root = new GameObject($"Portrait_{index + 1}");
            Undo.RegisterCreatedObjectUndo(root, "Place portrait");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.LookRotation(-normal, Vector3.up);   // local +Z points into the wall, -Z into the room

            // Frame: four borders around the photo and mat
            float innerW = w + matWidth * 2f, innerH = h + matWidth * 2f;
            Part(root.transform, "Top", new Vector3(0f, innerH / 2f + Border / 2f, -FrameDepth / 2f), new Vector3(innerW + Border * 2f, Border, FrameDepth), wood);
            Part(root.transform, "Bottom", new Vector3(0f, -innerH / 2f - Border / 2f, -FrameDepth / 2f), new Vector3(innerW + Border * 2f, Border, FrameDepth), wood);
            Part(root.transform, "Left", new Vector3(-innerW / 2f - Border / 2f, 0f, -FrameDepth / 2f), new Vector3(Border, innerH, FrameDepth), wood);
            Part(root.transform, "Right", new Vector3(innerW / 2f + Border / 2f, 0f, -FrameDepth / 2f), new Vector3(Border, innerH, FrameDepth), wood);
            Part(root.transform, "Mat", new Vector3(0f, 0f, -0.012f), new Vector3(innerW, innerH, 0.02f), matBoard);

            // The photo itself: a quad (its visible face is -Z), just in front of the mat
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Photo";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(root.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, -0.0235f);
            quad.transform.localRotation = Quaternion.identity;
            quad.transform.localScale = new Vector3(w, h, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = photoMat;
            quad.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // The frame's back sits against the wall
            root.transform.position = position + normal * 0.004f;
            root.transform.localScale = Vector3.one * scale;
            EditorUtility.SetDirty(root);
            return root;
        }

        static void Part(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            Object.DestroyImmediate(cube.GetComponent<Collider>());
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = localPosition;
            cube.transform.localScale = size;
            cube.GetComponent<Renderer>().sharedMaterial = material;
            cube.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
