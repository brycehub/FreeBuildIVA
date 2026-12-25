using System;
using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Flat shapes seen from above, as x and z. Always anticlockwise as drawn on paper.
	public static class Outlines
	{
		static float Turn(Vector2 a, Vector2 b, Vector2 c) { return (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x); }

		// The smallest shape without hollows around some points
		public static List<Vector2> Hull(List<Vector2> points)
		{
			points = new List<Vector2>(points);
			points.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
			List<Vector2> hull = new List<Vector2>();
			for (int pass = 0; pass < 2; ++pass)
			{
				int start = hull.Count;
				foreach (Vector2 p in points)
				{
					while (hull.Count >= start + 2 && Turn(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-6f) hull.RemoveAt(hull.Count - 1);
					hull.Add(p);
				}
				if (hull.Count > 0) hull.RemoveAt(hull.Count - 1);
				points.Reverse();
			}
			return hull;
		}

		// Every side moved out by the same distance, or in if it's negative
		public static List<Vector2> Grow(List<Vector2> outline, float by)
		{
			List<Vector2> grown = new List<Vector2>();
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 before = (outline[i] - outline[(i + outline.Count - 1) % outline.Count]).normalized, after = (outline[(i + 1) % outline.Count] - outline[i]).normalized;
				Vector2 one = new Vector2(before.y, -before.x), two = new Vector2(after.y, -after.x), away = (one + two).normalized;
				grown.Add(outline[i] + away * (by / Mathf.Max(0.3f, Vector2.Dot(away, one))));
			}
			return grown;
		}

		// The part of a shape on one side of a line: where "away" times the point is less than the limit
		public static List<Vector2> Clip(List<Vector2> outline, Vector2 away, float limit)
		{
			List<Vector2> kept = new List<Vector2>();
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 a = outline[i], b = outline[(i + 1) % outline.Count];
				float da = Vector2.Dot(away, a) - limit, db = Vector2.Dot(away, b) - limit;
				if (da <= 0) kept.Add(a);
				if ((da < 0 && db > 0) || (da > 0 && db < 0)) kept.Add(Vector2.Lerp(a, b, da / (da - db)));
			}
			for (int i = kept.Count - 1; i >= 0 && kept.Count > 1; --i) if ((kept[i] - kept[(i + 1) % kept.Count]).sqrMagnitude < 1e-9f) kept.RemoveAt(i);
			return kept;
		}

		public static Bounds Around(List<Vector2> outline, float low, float high)
		{
			Bounds bounds = new Bounds(new Vector3(outline[0].x, low, outline[0].y), Vector3.zero);
			foreach (Vector2 p in outline) { bounds.Encapsulate(new Vector3(p.x, low, p.y)); bounds.Encapsulate(new Vector3(p.x, high, p.y)); }
			return bounds;
		}
	}

	// Collects flat surfaces, each in one of several paints, and makes an object out of them. One metre is one picture.
	public class Solid
	{
		readonly List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
		readonly List<Vector2> uv = new List<Vector2>();
		readonly List<List<int>> triangles = new List<List<int>>();

		List<int> For(int paint)
		{
			while (triangles.Count <= paint) triangles.Add(new List<int>());
			return triangles[paint];
		}

		// Any flat shape without hollows, facing "normal"
		public void Face(int paint, Vector3 normal, params Vector3[] shape) { Face(paint, normal, Vector2.zero, shape); }

		public void Face(int paint, Vector3 normal, Vector2 shift, IList<Vector3> shape)
		{
			if (shape.Count < 3) return;
			normal = normal.normalized;
			Vector3 up = Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : (Vector3.up - normal * normal.y).normalized, right = Vector3.Cross(up, normal);
			int first = points.Count;
			foreach (Vector3 p in shape)
			{
				points.Add(p);
				normals.Add(normal);
				uv.Add(new Vector2(Vector3.Dot(p, right), Vector3.Dot(p, up)) + shift);
			}
			Vector3 turn = Vector3.zero;
			for (int i = 2; i < shape.Count; ++i) turn += Vector3.Cross(shape[i - 1] - shape[0], shape[i] - shape[0]);
			bool forwards = Vector3.Dot(turn, normal) > 0;
			List<int> into = For(paint);
			for (int i = 2; i < shape.Count; ++i) { into.Add(first); into.Add(first + (forwards ? i - 1 : i)); into.Add(first + (forwards ? i : i - 1)); }
		}

		// A flat plate with this outline, looking up or down
		public void Plate(List<Vector2> outline, float height, bool isUp, int paint)
		{
			Vector3[] shape = new Vector3[outline.Count];
			for (int i = 0; i < shape.Length; ++i) shape[i] = new Vector3(outline[i].x, height, outline[i].y);
			Face(paint, isUp ? Vector3.up : Vector3.down, shape);
		}

		// Walls along an outline, seen from inside it or from outside
		public void Band(List<Vector2> outline, float low, float high, bool isInside, int paint)
		{
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 a = outline[i], b = outline[(i + 1) % outline.Count], along = (b - a).normalized;
				Vector3 away = new Vector3(along.y, 0, -along.x);
				Face(paint, isInside ? -away : away, new Vector3(a.x, low, a.y), new Vector3(b.x, low, b.y), new Vector3(b.x, high, b.y), new Vector3(a.x, high, a.y));
			}
		}

		// A flat ring between two outlines, the outer one a rectangle
		public void Around(List<Vector2> hole, Rect area, float height, bool isUp, int paint)
		{
			Vector2 middle = Vector2.zero;
			foreach (Vector2 p in hole) middle += p / hole.Count;
			List<float> angles = new List<float>();
			foreach (Vector2 p in hole) angles.Add(Mathf.Atan2(p.y - middle.y, p.x - middle.x));
			foreach (Vector2 p in new[] { new Vector2(area.xMin, area.yMin), new Vector2(area.xMax, area.yMin), new Vector2(area.xMax, area.yMax), new Vector2(area.xMin, area.yMax) }) angles.Add(Mathf.Atan2(p.y - middle.y, p.x - middle.x));
			angles.Sort();
			for (int i = 0; i < angles.Count; ++i)
			{
				float one = angles[i], two = i + 1 < angles.Count ? angles[i + 1] : angles[0] + 2 * Mathf.PI;
				if (two - one < 1e-4f) continue;
				Vector2 a = Reach(hole, middle, one), b = Reach(hole, middle, two), c = Reach(area, middle, two), d = Reach(area, middle, one);
				Face(paint, isUp ? Vector3.up : Vector3.down, new Vector3(a.x, height, a.y), new Vector3(b.x, height, b.y), new Vector3(c.x, height, c.y), new Vector3(d.x, height, d.y));
			}
		}

		static Vector2 Reach(List<Vector2> outline, Vector2 from, float angle)
		{
			Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
			float far = 0;
			for (int i = 0; i < outline.Count; ++i)
			{
				Vector2 a = outline[i] - from, along = outline[(i + 1) % outline.Count] - outline[i];
				float cross = way.x * along.y - way.y * along.x;
				if (Mathf.Abs(cross) < 1e-9f) continue;
				float distance = (a.x * along.y - a.y * along.x) / cross, on = (a.x * way.y - a.y * way.x) / cross;
				if (distance > far && on > -1e-3f && on < 1.001f) far = distance;
			}
			return from + way * far;
		}

		static Vector2 Reach(Rect area, Vector2 from, float angle)
		{
			Vector2 way = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
			float x = Mathf.Abs(way.x) < 1e-6f ? float.MaxValue : ((way.x > 0 ? area.xMax : area.xMin) - from.x) / way.x, y = Mathf.Abs(way.y) < 1e-6f ? float.MaxValue : ((way.y > 0 ? area.yMax : area.yMin) - from.y) / way.y;
			return from + way * Mathf.Min(x, y);
		}

		public void Box(Vector3 low, Vector3 high, int paint)
		{
			for (int axis = 0; axis < 3; ++axis)
			{
				int u = (axis + 1) % 3, v = (axis + 2) % 3;
				for (int side = 0; side < 2; ++side)
				{
					Vector3 normal = Vector3.zero;
					normal[axis] = side == 0 ? -1 : 1;
					Vector3[] shape = new Vector3[4];
					for (int i = 0; i < 4; ++i)
					{
						shape[i][axis] = side == 0 ? low[axis] : high[axis];
						shape[i][u] = i == 0 || i == 3 ? low[u] : high[u];
						shape[i][v] = i < 2 ? low[v] : high[v];
					}
					Face(paint, normal, shape);
				}
			}
		}

		public void Post(Vector3 foot, float radius, float high, int paint)
		{
			const int sides = 20;
			int first = points.Count;
			for (int i = 0; i <= sides; ++i)
			{
				float a = i * 2 * Mathf.PI / sides;
				Vector3 away = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
				for (int k = 0; k < 2; ++k)
				{
					points.Add(foot + away * radius + Vector3.up * high * k);
					normals.Add(away);
					uv.Add(new Vector2(i * 0.05f, high * k));
				}
			}
			for (int i = 0; i < sides; ++i) { int a = first + i * 2; For(paint).AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 }); }
		}

		public Mesh ToMesh(string name)
		{
			Mesh mesh = new Mesh { name = name };
			mesh.SetVertices(points);
			mesh.SetNormals(normals);
			mesh.SetUVs(0, uv);
			mesh.subMeshCount = Mathf.Max(1, triangles.Count);
			for (int i = 0; i < triangles.Count; ++i) mesh.SetTriangles(triangles[i], i);
			mesh.RecalculateBounds();
			mesh.RecalculateTangents();
			return mesh;
		}

		public GameObject Make(string name, Transform parent, int layer, params Material[] paints)
		{
			GameObject made = new GameObject(name) { layer = layer };
			made.transform.SetParent(parent, false);
			made.AddComponent<MeshFilter>().sharedMesh = ToMesh(name);
			made.AddComponent<MeshRenderer>().sharedMaterials = paints;
			return made;
		}
	}
}
