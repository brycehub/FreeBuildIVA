// The inside of a flexible docking port (Flexible Docking by DMagic). Its end can be pushed aside and tilted, so there's no model for
// this: a soft tunnel is drawn from the cabin it sits on to wherever the end is right now, and drawn again whenever that moves.
// The walls you bump into are drawn along with it. The two hatches are FreeIva's own, one of them rides on the moving end.

using System;
using System.Collections.Generic;
using System.Reflection;
using FreeIva;
using UnityEngine;

namespace FreeBuildIVA
{
	// Never rename this: FlexPorts.cfg asks for it by name
	public class FlexTunnel : InternalModule
	{
		[KSPField] public float radius = 0.4f; // of the tunnel
		[KSPField] public float baseOpening = 0.36f, endOpening = 0.4f; // of the hatches at both ends, if they're narrower than that
		[KSPField] public float inset = 0.1f; // from the end of the port to its hatch
		[KSPField] public string texture = "FreeBuildIVA/Models/fbi-tube", glow = "FreeBuildIVA/Models/fbi-tube-glow";

		const int Sides = 28, SolidSides = 14, RingsPerFold = 4, Kerbals = 16, Visible = 20, Grips = 9;
		const float Fold = 0.075f, Deep = 0.022f, Straight = 0.06f, Narrowest = 0.27f; // a kerbal with a helmet on needs 0.225
		static readonly Quaternion turn = Quaternion.Euler(90, 0, 180); // how a cabin's own space is turned from its part's

		static readonly MethodInfo fitTube = typeof(FreeIvaHatch).GetMethod("SetTubeScale", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

		FreeIvaHatch end;
		Transform tip;
		Mesh skin, solid;
		MeshCollider wall;
		Light lamp;
		readonly List<BoxCollider> grips = new List<BoxCollider>();
		Vector3 drawnAt, drawnWay;
		FreeIvaHatch drawnTo;
		int folds;
		bool isBroken;

		public static bool IsIn(FreeIvaHatch hatch) { return hatch != null && hatch.internalModel != null && hatch.internalModel.GetComponentInChildren<FlexTunnel>(true) != null; }

		void Start()
		{
			if (!HighLogic.LoadedSceneIsFlight) return;
			foreach (ModuleDockingNode port in part.Modules.GetModules<ModuleDockingNode>()) if (port.nodeTransform != null) { tip = port.nodeTransform; break; }
			foreach (FreeIvaHatch hatch in internalModel.GetComponentsInChildren<FreeIvaHatch>(true)) if (!string.IsNullOrEmpty(hatch.dockingPortNodeName)) end = hatch;
			if (tip == null || end == null)
			{
				isBroken = true;
				OpenDoorways.Log("no way through " + part.partInfo.title + ": it has " + (tip == null ? "no docking point" : "no hatch"));
			}
		}

		void LateUpdate()
		{
			if (isBroken || tip == null || end == null || part == null || !HighLogic.LoadedSceneIsFlight) return;
			Vector3 at = Quaternion.Inverse(turn) * part.transform.InverseTransformPoint(tip.position);
			Vector3 way = (Quaternion.Inverse(turn) * part.transform.InverseTransformDirection(tip.forward)).normalized;
			bool hasMoved = skin == null || (at - drawnAt).sqrMagnitude > 1e-6f || Vector3.Dot(way, drawnWay) < 0.999998f;
			if (!hasMoved && drawnTo == end.ConnectedHatch) return;
			try
			{
				if (hasMoved) Draw(at, way);
				drawnAt = at;
				drawnWay = way;
				drawnTo = end.ConnectedHatch;
				// the short tunnel between the two hatches has to reach the other port again
				if (fitTube != null)
				{
					fitTube.Invoke(end, null);
					if (drawnTo != null) fitTube.Invoke(drawnTo, null);
				}
			}
			catch (Exception error)
			{
				isBroken = true;
				Debug.LogError("[FreeBuildIVA] couldn't draw the inside of " + part.partInfo.title + ": " + error);
			}
		}

		void OnDestroy()
		{
			if (skin != null) Destroy(skin);
			if (solid != null) Destroy(solid);
		}

		// ---- the way it goes ----

		struct Arc { public Vector3 From, Way, Side; public float Radius, Length; } // Radius 0: straight on. Side points to the middle of the circle.

		static Arc ArcTo(Vector3 from, Vector3 way, Vector3 to)
		{
			Vector3 step = to - from, side = step - way * Vector3.Dot(step, way);
			Arc arc = new Arc { From = from, Way = way, Length = step.magnitude };
			float aside = side.magnitude;
			if (aside < 1e-4f) return arc;
			arc.Side = side / aside;
			arc.Radius = step.sqrMagnitude / (2 * aside);
			arc.Length = arc.Radius * 2 * Mathf.Atan2(aside, Vector3.Dot(step, way));
			return arc;
		}

		static void Along(Arc arc, float far, out Vector3 at, out Vector3 way)
		{
			if (arc.Radius <= 0) { at = arc.From + arc.Way * far; way = arc.Way; return; }
			float angle = far / arc.Radius;
			at = arc.From + (arc.Way * Mathf.Sin(angle) + arc.Side * (1 - Mathf.Cos(angle))) * arc.Radius;
			way = arc.Way * Mathf.Cos(angle) + arc.Side * Mathf.Sin(angle);
		}

		// Straight for a bit at both ends, and two arcs that go over into each other in between: nothing bends more gently
		static List<Arc> Path(Vector3 a, Vector3 wayA, Vector3 b, Vector3 wayB)
		{
			float lead = Mathf.Min(Straight, (b - a).magnitude * 0.2f);
			Vector3 p = a + wayA * lead, q = b - wayB * lead, v = q - p, sum = wayA + wayB;
			float along = Vector3.Dot(v, sum), rest = 2 * (1 - Vector3.Dot(wayA, wayB)), d;
			if (rest > 1e-5f) d = (-along + Mathf.Sqrt(along * along + rest * v.sqrMagnitude)) / rest;
			else d = v.sqrMagnitude / Mathf.Max(1e-4f, 4 * Vector3.Dot(v, wayB));
			Vector3 middle = (p + q + (wayA - wayB) * d) * 0.5f;
			Arc back = ArcTo(q, -wayB, middle); // the second one is easier to find from its far end
			Vector3 at, way;
			Along(back, back.Length, out at, out way);
			Arc second = ArcTo(middle, -way, q);
			return new List<Arc> { new Arc { From = a, Way = wayA, Length = lead }, ArcTo(p, wayA, middle), second, new Arc { From = q, Way = wayB, Length = lead } };
		}

		struct Ring { public Vector3 At, Way, Right, Up; public float Radius, Far; }

		// Places along the way, evenly spread. The directions around it are carried along, so it doesn't twist.
		List<Ring> Rings(List<Arc> path, int count)
		{
			float length = 0;
			foreach (Arc arc in path) length += arc.Length;
			List<Ring> rings = new List<Ring>();
			Vector3 right = Vector3.zero, last = Vector3.zero;
			for (int i = 0; i <= count; ++i)
			{
				float far = length * i / count, left = far;
				int n = 0;
				while (n < path.Count - 1 && left > path[n].Length) left -= path[n++].Length;
				Ring ring = new Ring { Far = far };
				Along(path[n], left, out ring.At, out ring.Way);
				if (i == 0) right = Vector3.Cross(ring.Way, Mathf.Abs(ring.Way.y) > 0.9f ? Vector3.right : Vector3.up);
				else right = Quaternion.FromToRotation(last, ring.Way) * right;
				right = (right - ring.Way * Vector3.Dot(right, ring.Way)).normalized;
				last = ring.Way;
				ring.Right = right;
				ring.Up = Vector3.Cross(ring.Way, right);
				ring.Radius = radius;
				rings.Add(ring);
			}
			// in a bend that's tighter than the tunnel is wide its walls would fold through each other
			foreach (Arc arc in path)
			{
				if (arc.Radius <= 0) continue;
				float most = Mathf.Max(Narrowest, arc.Radius * 0.85f);
				if (most >= radius) continue;
				for (int i = 0; i < rings.Count; ++i) { Ring ring = rings[i]; ring.Radius = Mathf.Min(ring.Radius, most); rings[i] = ring; }
			}
			return rings;
		}

		// ---- drawing it ----

		void Draw(Vector3 tipAt, Vector3 tipWay)
		{
			AttachNode bottom = part.FindAttachNode("bottom");
			Vector3 from = Quaternion.Inverse(turn) * (bottom != null ? bottom.position : Vector3.zero), way = Quaternion.Inverse(turn) * Vector3.up;
			Vector3 to = tipAt - tipWay * inset;
			List<Arc> path = Path(from, way, to, tipWay);
			if (skin == null) Make(path);

			// the hatch at the end goes along. Its own tunnel leaves it downwards.
			Transform hatch = end.internalProp.transform;
			hatch.localPosition = to;
			hatch.localRotation = Quaternion.FromToRotation(Vector3.back, tipWay) * Quaternion.Euler(90, 0, 0);

			List<Ring> rings = Rings(path, folds * RingsPerFold), plain = Rings(path, Mathf.Max(12, folds));
			DrawSkin(rings);
			DrawSolid(plain);

			for (int i = 0; i < grips.Count; ++i)
			{
				Ring a = plain[plain.Count * i / (grips.Count + 1)], b = plain[Mathf.Min(plain.Count - 1, plain.Count * (i + 1) / (grips.Count + 1) + 1)];
				Vector3 step = b.At - a.At;
				Transform grip = grips[i].transform;
				grip.localPosition = (a.At + b.At) * 0.5f;
				grip.localRotation = Quaternion.LookRotation(step, a.Up);
				grips[i].size = new Vector3(0.3f, 0.3f, step.magnitude + 0.05f);
			}
			lamp.transform.localPosition = plain[plain.Count / 2].At;
			lamp.range = Mathf.Max(1.2f, rings[rings.Count - 1].Far * 0.9f);

			// FreeIva goes by this to tell which cabin someone is in
			InternalModuleFreeIva module = InternalModuleFreeIva.GetForModel(internalModel);
			if (module != null) module.ShellColliderBounds = solid.bounds;
		}

		void Make(List<Arc> path)
		{
			float longest = Mathf.Max(radius * 4, 0); // as many folds as it takes when it's out; pushed in they just come closer together
			foreach (Arc arc in path) longest = Mathf.Max(longest, arc.Length * 2);
			folds = Mathf.Clamp(Mathf.RoundToInt(longest / Fold), 12, 48);

			skin = new Mesh { name = "flexible tunnel" };
			solid = new Mesh { name = "flexible tunnel walls" };
			skin.MarkDynamic();
			solid.MarkDynamic();
			GameObject look = new GameObject("FreeBuildIVA flexible tunnel") { layer = Visible };
			look.transform.SetParent(internalModel.transform, false);
			look.AddComponent<MeshFilter>().sharedMesh = skin;
			MeshRenderer renderer = look.AddComponent<MeshRenderer>();
			Texture2D picture = GameDatabase.Instance.GetTexture(texture, false), shine = GameDatabase.Instance.GetTexture(glow, false);
			Material material = new Material(Shader.Find(shine != null ? "KSP/Emissive/Diffuse" : "KSP/Diffuse")) { mainTexture = picture };
			if (shine != null)
			{
				material.SetTexture("_Emissive", shine);
				material.SetColor("_EmissiveColor", Color.white);
			}
			renderer.sharedMaterial = material;
			renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

			GameObject walls = new GameObject("FreeBuildIVA flexible tunnel walls") { layer = Kerbals };
			walls.transform.SetParent(internalModel.transform, false);
			wall = walls.AddComponent<MeshCollider>();

			GameObject light = new GameObject("FreeBuildIVA flexible tunnel light") { layer = Visible };
			light.transform.SetParent(internalModel.transform, false);
			lamp = light.AddComponent<Light>();
			lamp.type = LightType.Point;
			lamp.color = new Color(1, 0.95f, 0.87f);
			lamp.intensity = 0.55f;
			lamp.cullingMask = 1 << Visible | 1 << Kerbals;

			MakeGrips();
		}

		// Something to hold on to all the way, for when it stands upright. The end hatch has a handrail, these work the same one.
		void MakeGrips()
		{
			InternalModule rail = null;
			foreach (InternalModule module in end.internalProp.GetComponentsInChildren<InternalModule>(true)) if (module.GetType().Name == "HandRail") rail = module;
			MethodInfo click = rail == null ? null : rail.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
			if (click == null) return;
			Action hold = (Action)Delegate.CreateDelegate(typeof(Action), rail, click);
			for (int i = 0; i < Grips; ++i)
			{
				GameObject grip = new GameObject("FreeBuildIVA flexible tunnel grip") { layer = Kerbals, tag = "Ladder" };
				grip.transform.SetParent(internalModel.transform, false);
				BoxCollider box = grip.AddComponent<BoxCollider>();
				box.isTrigger = true;
				grip.AddComponent<ClickWatcher>().AddMouseDownAction(hold);
				grips.Add(box);
			}
		}

		void DrawSkin(List<Ring> rings)
		{
			List<Vector3> points = new List<Vector3>(), normals = new List<Vector3>();
			List<Vector2> uv = new List<Vector2>();
			List<int> triangles = new List<int>();
			float length = Mathf.Max(0.01f, rings[rings.Count - 1].Far), steep = Mathf.Min(1.2f, Mathf.PI * Deep * folds / length);
			for (int i = 0; i < rings.Count; ++i)
			{
				Ring ring = rings[i];
				float phase = 2 * Mathf.PI * i / RingsPerFold, r = ring.Radius - Deep * 0.5f * (1 - Mathf.Cos(phase)), lean = -Mathf.Sin(phase) * steep;
				for (int k = 0; k <= Sides; ++k)
				{
					float angle = 2 * Mathf.PI * k / Sides;
					Vector3 outward = ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle);
					points.Add(ring.At + outward * r);
					normals.Add((-outward + ring.Way * lean).normalized);
					uv.Add(new Vector2(k / (float)Sides, i / (float)RingsPerFold));
				}
			}
			Tube(triangles, rings.Count, Sides + 1, false);
			Lip(points, normals, uv, triangles, rings[0], baseOpening, 1);
			Lip(points, normals, uv, triangles, rings[rings.Count - 1], endOpening, -1);
			skin.Clear();
			skin.SetVertices(points);
			skin.SetNormals(normals);
			skin.SetUVs(0, uv);
			skin.SetTriangles(triangles, 0);
			skin.RecalculateBounds();
		}

		void DrawSolid(List<Ring> rings)
		{
			List<Vector3> points = new List<Vector3>();
			List<int> triangles = new List<int>();
			foreach (Ring ring in rings)
			{
				for (int k = 0; k < SolidSides; ++k)
				{
					float angle = 2 * Mathf.PI * k / SolidSides;
					points.Add(ring.At + (ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle)) * (ring.Radius - Deep * 0.5f));
				}
			}
			Tube(triangles, rings.Count, SolidSides, true);
			Lip(points, null, null, triangles, rings[0], baseOpening, 1);
			Lip(points, null, null, triangles, rings[rings.Count - 1], endOpening, -1);
			solid.Clear();
			solid.SetVertices(points);
			solid.SetTriangles(triangles, 0);
			solid.RecalculateBounds();
			wall.sharedMesh = null;
			wall.sharedMesh = solid;
		}

		// The sides of it, facing inwards
		static void Tube(List<int> triangles, int rings, int around, bool isClosed)
		{
			for (int i = 0; i + 1 < rings; ++i)
			{
				for (int k = 0; k < (isClosed ? around : around - 1); ++k)
				{
					int a = i * around + k, b = i * around + (k + 1) % around, c = a + around, d = b + around;
					triangles.AddRange(new[] { a, c, b, b, c, d });
				}
			}
		}

		// Where the hatch is narrower than the tunnel: a flat ring that closes the rest. "inward" is which way along the tunnel it faces.
		void Lip(List<Vector3> points, List<Vector3> normals, List<Vector2> uv, List<int> triangles, Ring ring, float opening, int inward)
		{
			if (opening >= ring.Radius - Deep) return;
			int first = points.Count;
			for (int k = 0; k <= Sides; ++k)
			{
				float angle = 2 * Mathf.PI * k / Sides;
				Vector3 outward = ring.Right * Mathf.Cos(angle) + ring.Up * Mathf.Sin(angle);
				points.Add(ring.At + outward * opening);
				points.Add(ring.At + outward * (ring.Radius + 0.02f));
				if (normals == null) continue;
				normals.Add(ring.Way * inward);
				normals.Add(ring.Way * inward);
				uv.Add(new Vector2(0.03f, 0.3f));
				uv.Add(new Vector2(0.06f, 0.5f));
			}
			for (int k = 0; k < Sides; ++k)
			{
				int a = first + 2 * k, b = a + 1, c = a + 2, d = a + 3;
				triangles.AddRange(inward > 0 ? new[] { a, b, c, c, b, d } : new[] { a, c, b, c, d, b });
			}
		}
	}
}
