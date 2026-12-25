using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Bracket corners around whatever is under the mouse or in the hand
	public class Marker
	{
		public static readonly Color Hover = new Color(0.55f, 0.85f, 1), Good = new Color(0.45f, 1, 0.45f), Bad = new Color(1, 0.35f, 0.25f);
		public static Color Chosen { get { return Ui.Accent; } }

		readonly GameObject body;
		readonly Mesh mesh;
		readonly Material material;
		readonly List<Vector3> points = new List<Vector3>();
		readonly List<int> triangles = new List<int>();

		public Marker()
		{
			body = new GameObject("InteriorBuilder marker") { layer = 20 };
			mesh = new Mesh();
			mesh.MarkDynamic();
			body.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer renderer = body.AddComponent<MeshRenderer>();
			Shader shader = Shader.Find("KSP/UnlitColor") ?? Shader.Find("Unlit/Color");
			material = new Material(shader);
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
			renderer.receiveShadows = false;
			body.SetActive(false);
		}

		public void Hide() { if (body.activeSelf) body.SetActive(false); }

		public void Show(Transform around, Bounds bounds, Color color, Camera camera)
		{
			body.SetActive(true);
			material.color = color;
			body.transform.position = around.position;
			body.transform.rotation = around.rotation;
			Vector3 scale = around.lossyScale;
			Vector3 center = Vector3.Scale(bounds.center, scale), half = Vector3.Scale(bounds.extents, scale);
			half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
			float distance = Vector3.Distance(camera.transform.position, around.TransformPoint(bounds.center));
			float thick = Mathf.Clamp(distance * 0.0016f, 0.0004f, 0.02f);
			half += Vector3.one * (thick + 0.004f);

			points.Clear();
			triangles.Clear();
			for (int i = 0; i < 8; ++i)
			{
				Vector3 sign = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
				Vector3 corner = center + Vector3.Scale(half, sign);
				for (int axis = 0; axis < 3; ++axis)
				{
					float length = Mathf.Min(half[axis] * 0.5f, 0.12f);
					Vector3 along = Vector3.zero;
					along[axis] = -sign[axis] * length;
					Bar(corner, corner + along, thick);
				}
			}
			mesh.Clear();
			mesh.SetVertices(points);
			mesh.SetTriangles(triangles, 0);
			mesh.RecalculateBounds();
		}

		static readonly int[] faces = { 0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5 };

		void Bar(Vector3 a, Vector3 b, float thick)
		{
			Vector3 low = Vector3.Min(a, b) - Vector3.one * thick, high = Vector3.Max(a, b) + Vector3.one * thick;
			int first = points.Count;
			for (int i = 0; i < 8; ++i) points.Add(new Vector3((i & 1) == 0 ? low.x : high.x, (i & 2) == 0 ? low.y : high.y, (i & 4) == 0 ? low.z : high.z));
			foreach (int f in faces) triangles.Add(first + f);
		}

		public void Destroy()
		{
			Object.Destroy(body);
			Object.Destroy(mesh);
			Object.Destroy(material);
		}
	}
}
