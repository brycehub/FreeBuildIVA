using System.Collections.Generic;
using UnityEngine;

namespace FreeBuildIVA.Builder
{
	// Takes the little pictures for the parts list
	public class Icons
	{
		const int Layer = 7, Size = 96; // a layer the game doesn't use

		static readonly Vector3 studio = new Vector3(0, -6000, 0);
		readonly Camera camera;
		readonly Light key, fill;
		readonly GameObject holder;
		readonly RenderTexture target;
		readonly List<Entry> waiting = new List<Entry>();

		public Icons()
		{
			holder = new GameObject("InteriorBuilder studio");
			Object.DontDestroyOnLoad(holder);
			holder.transform.position = studio;
			target = new RenderTexture(Size * 2, Size * 2, 24, RenderTextureFormat.ARGB32);
			GameObject eye = new GameObject("camera");
			eye.transform.SetParent(holder.transform, false);
			camera = eye.AddComponent<Camera>();
			camera.enabled = false;
			camera.orthographic = true;
			camera.cullingMask = 1 << Layer;
			camera.clearFlags = CameraClearFlags.SolidColor;
			camera.targetTexture = target;
			camera.allowHDR = false;
			camera.allowMSAA = false;
			camera.renderingPath = RenderingPath.Forward;
			key = MakeLight("key", 0.95f, new Vector3(35, 205, 0));
			fill = MakeLight("fill", 0.4f, new Vector3(20, 110, 0));
		}

		Light MakeLight(string name, float strength, Vector3 angles)
		{
			GameObject lamp = new GameObject(name);
			lamp.transform.SetParent(holder.transform, false);
			lamp.transform.rotation = Quaternion.Euler(angles);
			Light light = lamp.AddComponent<Light>();
			light.type = LightType.Directional;
			light.intensity = strength;
			light.cullingMask = 1 << Layer;
			light.shadows = LightShadows.None;
			light.enabled = false;
			return light;
		}

		public void Ask(Entry entry)
		{
			if (entry.Icon == null && !waiting.Contains(entry)) waiting.Add(entry);
		}

		public void ForgetWaiting() { waiting.Clear(); }

		// Two a frame is quick enough to look instant, without stuttering
		public void Work(int count)
		{
			while (count-- > 0 && waiting.Count > 0)
			{
				Entry entry = waiting[0];
				waiting.RemoveAt(0);
				entry.Icon = Take(entry);
			}
		}

		Texture2D Take(Entry entry)
		{
			Texture2D picture = new Texture2D(Size, Size, TextureFormat.ARGB32, false) { wrapMode = TextureWrapMode.Clamp };
			GameObject body = Room.MakeBody(entry.Source, true, null, null);
			try
			{
				if (body != null) Pose(body, entry);
				key.enabled = fill.enabled = true;
				// Once in front of black and once in front of white. The difference tells how much you can see through it,
				// whatever the materials do, so the picture fits on any button.
				Color32[] dark = Shoot(picture, Color.black), light = Shoot(picture, Color.white);
				for (int i = 0; i < dark.Length; ++i)
				{
					Color32 d = dark[i], l = light[i];
					int solid = 255 - Mathf.Clamp(((l.r - d.r) + (l.g - d.g) + (l.b - d.b)) / 3, 0, 255);
					if (solid > 0 && solid < 255) d = new Color32((byte)Mathf.Min(255, d.r * 255 / solid), (byte)Mathf.Min(255, d.g * 255 / solid), (byte)Mathf.Min(255, d.b * 255 / solid), 255);
					d.a = (byte)solid;
					dark[i] = d;
				}
				picture.SetPixels32(dark);
				picture.Apply(false, true);
			}
			finally
			{
				key.enabled = fill.enabled = false;
				if (body != null) Object.DestroyImmediate(body);
			}
			return picture;
		}

		Color32[] Shoot(Texture2D onto, Color backdrop)
		{
			RenderTexture before = RenderTexture.active, small = RenderTexture.GetTemporary(Size, Size, 0, RenderTextureFormat.ARGB32);
			camera.backgroundColor = backdrop;
			camera.Render();
			Graphics.Blit(target, small);
			RenderTexture.active = small;
			onto.ReadPixels(new Rect(0, 0, Size, Size), 0, 0);
			RenderTexture.active = before;
			RenderTexture.ReleaseTemporary(small);
			return onto.GetPixels32();
		}

		void Pose(GameObject body, Entry entry)
		{
			foreach (Transform part in body.GetComponentsInChildren<Transform>(true)) part.gameObject.layer = Layer;
			foreach (Light light in body.GetComponentsInChildren<Light>(true)) light.enabled = false;
			Quaternion rotation = Quaternion.Inverse(Quaternion.LookRotation(entry.Front, entry.Up));
			body.transform.SetParent(holder.transform, false);
			body.transform.localScale = body.transform.localScale;
			body.transform.localRotation = rotation;
			body.transform.localPosition = -(rotation * Vector3.Scale(entry.Bounds.center, body.transform.localScale));

			Vector3 from = entry.Sticks ? new Vector3(0.35f, 1, 0.55f) : new Vector3(0.75f, 0.55f, 1);
			camera.transform.position = studio + from.normalized * 10;
			camera.transform.LookAt(studio, entry.Sticks ? Vector3.forward : Vector3.up);
			camera.nearClipPlane = 0.1f;
			camera.farClipPlane = 30;
			float reach = 0;
			Matrix4x4 toEye = camera.transform.worldToLocalMatrix * holder.transform.localToWorldMatrix * Matrix4x4.Rotate(rotation);
			Vector3 half = Vector3.Scale(entry.Bounds.extents, body.transform.localScale);
			for (int i = 0; i < 8; ++i)
			{
				Vector3 corner = toEye.MultiplyVector(new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z));
				reach = Mathf.Max(reach, Mathf.Max(Mathf.Abs(corner.x), Mathf.Abs(corner.y)));
			}
			camera.orthographicSize = Mathf.Max(0.002f, reach * 1.08f);
		}
	}
}
