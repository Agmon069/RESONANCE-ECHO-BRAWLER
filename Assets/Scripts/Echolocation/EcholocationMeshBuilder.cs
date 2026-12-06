using System.Collections.Generic;
using UnityEngine;

namespace EcholocationGame
{
    public static class EcholocationMeshBuilder
    {
        private static Mesh _wedgeRampMesh;
        private static Mesh _pyramidMesh;

        public static Mesh GetOrCreateWedgeRampMesh()
        {
            if (_wedgeRampMesh != null) return _wedgeRampMesh;

            Mesh mesh = new Mesh { name = "Echolocation_WedgeRamp" };

            Vector3 blf = new Vector3(-0.5f, -0.5f, -0.5f);
            Vector3 brf = new Vector3( 0.5f, -0.5f, -0.5f);
            Vector3 blb = new Vector3(-0.5f, -0.5f,  0.5f);
            Vector3 brb = new Vector3( 0.5f, -0.5f,  0.5f);
            Vector3 tlb = new Vector3(-0.5f,  0.5f,  0.5f);
            Vector3 trb = new Vector3( 0.5f,  0.5f,  0.5f);

            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector4> uv2s = new List<Vector4>();
            List<int> tris = new List<int>();

            // Helper to add a Quad face (uses UV [0,1]^2 for 4 outer edges, uv2.w = 0)
            void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
            {
                int start = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                tris.Add(start + 0); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start + 0); tris.Add(start + 2); tris.Add(start + 3);
            }

            // Helper to add a Triangle face (uses barycentric uv2.xyz for 3 outer edges, uv2.w = 1)
            void AddTriangle(Vector3 v0, Vector3 v1, Vector3 v2)
            {
                int start = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2);
                uvs.Add(new Vector2(0.5f, 0.5f));
                uvs.Add(new Vector2(0.5f, 0.5f));
                uvs.Add(new Vector2(0.5f, 0.5f));
                uv2s.Add(new Vector4(1f, 0f, 0f, 1f));
                uv2s.Add(new Vector4(0f, 1f, 0f, 1f));
                uv2s.Add(new Vector4(0f, 0f, 1f, 1f));
                tris.Add(start + 0); tris.Add(start + 1); tris.Add(start + 2);
            }

            // 1. Sloped Top Quad
            AddQuad(blf, tlb, trb, brf);
            // 2. Back Vertical Quad
            AddQuad(brb, trb, tlb, blb);
            // 3. Bottom Horizontal Quad
            AddQuad(blb, blf, brf, brb);
            // 4. Left Triangle Side
            AddTriangle(blb, tlb, blf);
            // 5. Right Triangle Side
            AddTriangle(brf, trb, brb);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, uv2s);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _wedgeRampMesh = mesh;
            return _wedgeRampMesh;
        }

        public static Mesh GetOrCreatePyramidMesh()
        {
            if (_pyramidMesh != null) return _pyramidMesh;

            Mesh mesh = new Mesh { name = "Echolocation_Pyramid" };

            Vector3 blf = new Vector3(-0.5f, -0.5f, -0.5f);
            Vector3 brf = new Vector3( 0.5f, -0.5f, -0.5f);
            Vector3 blb = new Vector3(-0.5f, -0.5f,  0.5f);
            Vector3 brb = new Vector3( 0.5f, -0.5f,  0.5f);
            Vector3 apex = new Vector3(0f, 0.5f, 0f);

            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<Vector4> uv2s = new List<Vector4>();
            List<int> tris = new List<int>();

            void AddQuad(Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3)
            {
                int start = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2); verts.Add(v3);
                uvs.Add(new Vector2(0f, 0f));
                uvs.Add(new Vector2(0f, 1f));
                uvs.Add(new Vector2(1f, 1f));
                uvs.Add(new Vector2(1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                uv2s.Add(new Vector4(1f, 1f, 1f, 0f));
                tris.Add(start + 0); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start + 0); tris.Add(start + 2); tris.Add(start + 3);
            }

            void AddTriangle(Vector3 v0, Vector3 v1, Vector3 v2)
            {
                int start = verts.Count;
                verts.Add(v0); verts.Add(v1); verts.Add(v2);
                uvs.Add(new Vector2(0.5f, 0.5f));
                uvs.Add(new Vector2(0.5f, 0.5f));
                uvs.Add(new Vector2(0.5f, 0.5f));
                uv2s.Add(new Vector4(1f, 0f, 0f, 1f));
                uv2s.Add(new Vector4(0f, 1f, 0f, 1f));
                uv2s.Add(new Vector4(0f, 0f, 1f, 1f));
                tris.Add(start + 0); tris.Add(start + 1); tris.Add(start + 2);
            }

            // Base Quad
            AddQuad(blb, blf, brf, brb);
            // 4 Triangular Sides
            AddTriangle(blf, apex, brf);
            AddTriangle(brf, apex, brb);
            AddTriangle(brb, apex, blb);
            AddTriangle(blb, apex, blf);

            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, uv2s);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _pyramidMesh = mesh;
            return _pyramidMesh;
        }

        public static GameObject CreateBox(string name, Vector3 position, Vector3 scale, Quaternion rotation, Transform parent = null, float alwaysVisible = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;

            ConfigureSurface(go, EchoShapeMode.BoxOrPlane, EchoPrimitiveKind.ExistingMesh, alwaysVisible);
            return go;
        }

        public static GameObject CreateSphere(string name, Vector3 position, Vector3 scale, Transform parent = null, float alwaysVisible = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;

            ConfigureSurface(go, EchoShapeMode.Sphere, EchoPrimitiveKind.ExistingMesh, alwaysVisible);
            return go;
        }

        public static GameObject CreateCylinder(string name, Vector3 position, Vector3 scale, Quaternion rotation, Transform parent = null, float alwaysVisible = 0f)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;

            ConfigureSurface(go, EchoShapeMode.Cylinder, EchoPrimitiveKind.ExistingMesh, alwaysVisible);
            return go;
        }

        public static GameObject CreateTriangleRamp(string name, Vector3 position, Vector3 scale, Quaternion rotation, Transform parent = null, bool convexCollider = false, float alwaysVisible = 0f)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;

            Mesh mesh = GetOrCreateWedgeRampMesh();
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            go.AddComponent<MeshRenderer>();

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = convexCollider;

            ConfigureSurface(go, EchoShapeMode.TriangleOrRamp, EchoPrimitiveKind.TriangleRamp, alwaysVisible);
            return go;
        }

        public static GameObject CreatePyramid(string name, Vector3 position, Vector3 scale, Quaternion rotation, Transform parent = null, bool convexCollider = true, float alwaysVisible = 0f)
        {
            GameObject go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.rotation = rotation;
            go.transform.localScale = scale;

            Mesh mesh = GetOrCreatePyramidMesh();
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            go.AddComponent<MeshRenderer>();

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;
            mc.convex = convexCollider;

            ConfigureSurface(go, EchoShapeMode.TriangleOrRamp, EchoPrimitiveKind.TrianglePyramid, alwaysVisible);
            return go;
        }

        public static void ConfigureSurface(GameObject go, EchoShapeMode mode, EchoPrimitiveKind kind = EchoPrimitiveKind.ExistingMesh, float alwaysVisible = 0f, float edgeWidth = 1.65f)
        {
            EcholocationSurface surf = go.GetComponent<EcholocationSurface>();
            if (surf == null)
            {
                surf = go.AddComponent<EcholocationSurface>();
            }
            surf.shapeMode = mode;
            surf.primitiveKind = kind;
            surf.alwaysVisibleEdge = alwaysVisible;
            surf.edgeWidth = edgeWidth;
            surf.ApplySetup();
        }

        public static GameObject CreateYellowKeyVisual(string name, Vector3 position, Transform parent = null, bool withCollider = true)
        {
            Color keyYellow = new Color(1f, 0.90f, 0.10f, 1f);
            GameObject keyRoot = new GameObject(name);
            if (parent != null) keyRoot.transform.SetParent(parent, false);
            keyRoot.transform.position = position;

            // Kepala kunci (ring/silinder pipih)
            GameObject head = CreateCylinder("Key_Head", Vector3.zero, new Vector3(0.24f, 0.04f, 0.24f), Quaternion.Euler(90f, 0f, 0f), keyRoot.transform, 0.6f);
            head.transform.localPosition = new Vector3(-0.18f, 0f, 0f);
            SetPartYellowAndStrip(head, keyYellow);

            // Batang kunci
            GameObject shaft = CreateBox("Key_Shaft", Vector3.zero, new Vector3(0.36f, 0.055f, 0.055f), Quaternion.identity, keyRoot.transform, 0.6f);
            shaft.transform.localPosition = new Vector3(0.08f, 0f, 0f);
            SetPartYellowAndStrip(shaft, keyYellow);

            // Gigi kunci 1 & 2
            GameObject tooth1 = CreateBox("Key_Tooth1", Vector3.zero, new Vector3(0.06f, 0.11f, 0.055f), Quaternion.identity, keyRoot.transform, 0.6f);
            tooth1.transform.localPosition = new Vector3(0.16f, -0.07f, 0f);
            SetPartYellowAndStrip(tooth1, keyYellow);

            GameObject tooth2 = CreateBox("Key_Tooth2", Vector3.zero, new Vector3(0.06f, 0.14f, 0.055f), Quaternion.identity, keyRoot.transform, 0.6f);
            tooth2.transform.localPosition = new Vector3(0.25f, -0.085f, 0f);
            SetPartYellowAndStrip(tooth2, keyYellow);

            if (withCollider)
            {
                SphereCollider triggerCol = keyRoot.AddComponent<SphereCollider>();
                triggerCol.radius = 0.42f;
                triggerCol.isTrigger = true;
            }

            return keyRoot;
        }

        private static void SetPartYellowAndStrip(GameObject go, Color col)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null)
            {
                if (Application.isPlaying) Object.Destroy(c);
                else Object.DestroyImmediate(c);
            }
            EcholocationSurface surf = go.GetComponent<EcholocationSurface>();
            if (surf != null)
            {
                surf.edgeColor = col;
                surf.edgeWidth = 2.0f;
                surf.ApplySetup();
            }
        }

        public static GameObject CreateGreenExitDoor(string name, Vector3 position, Quaternion rotation, Transform parent = null)
        {
            Color doorGreen = new Color(0.15f, 1.0f, 0.32f, 1f);
            GameObject doorRoot = new GameObject(name);
            if (parent != null) doorRoot.transform.SetParent(parent, false);
            doorRoot.transform.position = position;
            doorRoot.transform.rotation = rotation;

            // Kusen Kiri, Kanan, Atas (tidak terlihat kecuali terkena echo)
            GameObject jambL = CreateBox("Door_JambL", Vector3.zero, new Vector3(0.22f, 3.2f, 0.45f), Quaternion.identity, doorRoot.transform, 0f);
            jambL.transform.localPosition = new Vector3(-1.25f, 0f, 0f);
            SetDoorSurface(jambL, doorGreen);

            GameObject jambR = CreateBox("Door_JambR", Vector3.zero, new Vector3(0.22f, 3.2f, 0.45f), Quaternion.identity, doorRoot.transform, 0f);
            jambR.transform.localPosition = new Vector3(1.25f, 0f, 0f);
            SetDoorSurface(jambR, doorGreen);

            GameObject lintel = CreateBox("Door_Lintel", Vector3.zero, new Vector3(2.72f, 0.24f, 0.45f), Quaternion.identity, doorRoot.transform, 0f);
            lintel.transform.localPosition = new Vector3(0f, 1.55f, 0f);
            SetDoorSurface(lintel, doorGreen);

            // Daun Pintu Hijau (tidak terlihat kecuali terkena echo)
            GameObject leaf = CreateBox("Door_Leaf", Vector3.zero, new Vector3(2.26f, 2.95f, 0.24f), Quaternion.identity, doorRoot.transform, 0f);
            leaf.transform.localPosition = new Vector3(0f, -0.04f, 0f);
            SetDoorSurface(leaf, doorGreen);

            // Gagang / Lubang Kunci pada Daun Pintu
            GameObject lockPanel = CreateBox("Door_LockIndicator", Vector3.zero, new Vector3(0.26f, 0.36f, 0.30f), Quaternion.identity, leaf.transform, 0f);
            lockPanel.transform.localPosition = new Vector3(0.32f, -0.04f, 0f);
            Collider lc = lockPanel.GetComponent<Collider>();
            if (lc != null)
            {
                if (Application.isPlaying) Object.Destroy(lc);
                else Object.DestroyImmediate(lc);
            }
            EcholocationSurface lockSurf = lockPanel.GetComponent<EcholocationSurface>();
            if (lockSurf != null)
            {
                lockSurf.edgeColor = new Color(1f, 0.9f, 0.1f, 1f);
                lockSurf.edgeWidth = 2.2f;
                lockSurf.ApplySetup();
            }

            EcholocationExitDoor exitDoor = doorRoot.AddComponent<EcholocationExitDoor>();
            exitDoor.doorOutlineColor = doorGreen;
            exitDoor.doorLeaf = leaf.transform;

            return doorRoot;
        }

        private static void SetDoorSurface(GameObject go, Color col)
        {
            EcholocationSurface surf = go.GetComponent<EcholocationSurface>();
            if (surf != null)
            {
                surf.edgeColor = col;
                surf.edgeWidth = 2.1f;
                surf.ApplySetup();
            }
        }
    }
}
