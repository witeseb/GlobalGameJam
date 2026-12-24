using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Tools > Showcase > Build Showcase Scene: (re)builds Assets/Scenes/Showcase.unity, one room with
// every prefab in Assets/Prefab on display, grouped into zones, plus a material gallery and a
// shadow test set. ShowcaseController runs it in play mode.
//
// Prefabs are found and sorted into zones by rule (see Categorize), so rerun this after adding
// prefabs and they show up. The scene isn't in Build Settings: it's a development tool.
public static class ShowcaseSceneBuilder
{
	const string ScenePath = "Assets/Scenes/Showcase.unity";
	const string PrefabFolder = "Assets/Prefab";
	const string MaterialFolder = "Assets/Material";
	const string VolumeProfilePath = "Assets/Scenes/Level/Global Volume Profile.asset";
	const string GeneratedFolder = "Assets/Scenes/Showcase Assets";   // materials the builder makes
	const string LabelFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
	const string LabelMaterialPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF - Outline.mat";

	const float Cell = 2.5f;           // Tile_* size
	const float WallHeight = 2.5f;     // one Tile_Wall
	const int WallLayers = 2;          // 5 m ceiling: the boss and the Room_* prefabs are taller than one tile
	const float WallOutset = 0.1f;     // Tile_Wall sits this far outside its cell edge
	const int LightEvery = 3;          // a ceiling light every N cells
	const float PlinthHeight = 0.6f;
	const float Aisle = 4f;
	const float Margin = 4f;
	const float FrontMargin = 12f;     // the camera side (-Z): room to frame the characters from the front
	const float MinRoomWidth = 50f;

	// Level lighting (Level.unity), so the "Game look" preset matches the game.
	static readonly Color AmbientSky = new Color(0.1098f, 0.1647f, 0.2902f);
	static readonly Color AmbientEquator = new Color(0.1843f, 0.3098f, 0.4784f);
	static readonly Color AmbientGround = new Color(0.0431f, 0.0706f, 0.1255f);
	static readonly Color FogColor = new Color(0.3354f, 0.3984f, 0.4528f);
	const float FogDensity = 0.05f;

	class Item
	{
		public string name;
		public string source;
		public GameObject prefab;        // for Reset; null when not a prefab
		public Func<GameObject> create;
		public bool character;
		public int order;
	}

	class Zone
	{
		public string name;
		public float maxWidth;
		public float gap;
		public readonly List<Item> items = new List<Item>();
		public Zone(string name, float maxWidth, float gap) { this.name = name; this.maxWidth = maxWidth; this.gap = gap; }
	}

	// Laid-out exhibit, before the zone is moved into place.
	class Placed
	{
		public Transform root;
		public float width, depth;
	}

	// Builds, saves and opens the scene (asks to save the open scenes first).
	[MenuItem("Tools/Showcase/Build Showcase Scene")]
	public static void Build()
	{
		if (EditorApplication.isPlaying)
		{
			Debug.LogWarning("[Showcase] Leave play mode first.");
			return;
		}
		if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
			return;

		var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		Populate(scene);
	}

	// Builds and saves the scene next to the open ones, then closes it: the open scenes, saved or
	// not, are left as they were. For scripted rebuilds.
	public static void BuildInBackground()
	{
		if (EditorApplication.isPlaying)
		{
			Debug.LogWarning("[Showcase] Leave play mode first.");
			return;
		}
		var previous = EditorSceneManager.GetActiveScene();
		var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
		// RenderSettings belong to the active scene.
		EditorSceneManager.SetActiveScene(scene);
		try
		{
			Populate(scene);
		}
		finally
		{
			if (previous.IsValid())
				EditorSceneManager.SetActiveScene(previous);
			EditorSceneManager.CloseScene(scene, true);
		}
	}

	static void Populate(UnityEngine.SceneManagement.Scene scene)
	{
		var zones = CollectZones();

		var exhibitsRoot = new GameObject("Exhibits").transform;
		var zoneLabels = new GameObject("Zone Labels").transform;
		Rect area = LayOut(zones, exhibitsRoot, zoneLabels);

		var room = new GameObject("Room").transform;
		BuildRoom(area, room, out Transform roof, out Transform ceilingLights);

		Light sun = CreateLighting();
		ShowcaseCamera camera = CreateCamera(area);
		CreateEventSystem();

		var controller = new GameObject("Showcase").AddComponent<ShowcaseController>();
		controller.showcaseCamera = camera;
		controller.sun = sun;
		controller.roof = roof;
		controller.ceilingLights = ceilingLights;
		controller.exhibitsRoot = exhibitsRoot;
		controller.zoneLabels = zoneLabels;

		AssetDatabase.SaveAssets();
		EditorSceneManager.SaveScene(scene, ScenePath);
		int count = zones.Sum(z => z.items.Count);
		Debug.Log($"[Showcase] Built {ScenePath}: {count} exhibits in {zones.Count(z => z.items.Count > 0)} zones, room {area.width:0} x {area.height:0} m.");
	}

	// ================= WHAT GOES ON DISPLAY =================

	static List<Zone> CollectZones()
	{
		var characters = new Zone("Characters", 30f, 6f);
		var gameplay = new Zone("Gameplay", 12f, 1.2f);
		var furniture = new Zone("Furniture", 30f, 1.5f);
		var ingredients = new Zone("Ingredients", 13f, 0.9f);
		var materials = new Zone("Materials", 16f, 0.6f);
		var shadows = new Zone("Shadow test", 12f, 1f);
		var architecture = new Zone("Architecture", 30f, 2f);
		var rooms = new Zone("Rooms", 60f, 3f);
		var zones = new List<Zone> { characters, gameplay, ingredients, furniture, materials, shadows, architecture, rooms };

		var usedMaterials = new List<Material>();

		var paths = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabFolder })
			.Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToList();

		foreach (string path in paths)
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null || path.Contains("/UI/") || prefab.GetComponentInChildren<Canvas>(true) != null)
				continue;

			CollectMaterials(prefab, usedMaterials);

			// The player prefab is a camera rig; show the mouse models it swaps between instead.
			var mask = prefab.GetComponentInChildren<PlayerMask>(true);
			if (mask != null)
			{
				AddModelCopy(characters, "Mouse", mask.unmaskedModel, path + "  (Unmasked)");
				AddModelCopy(characters, "Mouse (masked)", mask.maskedModel, path + "  (Masked)");
				continue;
			}

			Zone zone = Categorize(path, prefab, characters, gameplay, furniture, ingredients, architecture, rooms);
			var item = new Item
			{
				name = Path.GetFileNameWithoutExtension(path),
				source = path,
				prefab = prefab,
				create = () => (GameObject)PrefabUtility.InstantiatePrefab(prefab),
				character = zone == characters,
				order = prefab.GetComponentInChildren<BossCatAI>(true) != null ? 2 : 1,
			};
			zone.items.Add(item);
		}

		// Mice first, then cats, then the boss (its walk circle is the widest, so it goes last).
		characters.items.Sort((a, b) => a.order != b.order ? a.order.CompareTo(b.order) : string.CompareOrdinal(a.name, b.name));

		AddMaterialGallery(materials, usedMaterials);
		shadows.items.Add(new Item { name = "Shadow test set", source = "Generated: primitives for shadow and light-leak checks", create = CreateShadowTestSet });

		zones.RemoveAll(z => z.items.Count == 0);
		return zones;
	}

	static Zone Categorize(string path, GameObject prefab, Zone characters, Zone gameplay, Zone furniture,
		Zone ingredients, Zone architecture, Zone rooms)
	{
		string file = Path.GetFileNameWithoutExtension(path);
		if (path.Contains("/Ingredients/")) return ingredients;
		if (file.StartsWith("Room_")) return rooms;
		if (path.Contains("/Tiles/") || path.Contains("/Hallways/") || file.StartsWith("Hallway") || file.StartsWith("Colum"))
			return architecture;
		if (prefab.GetComponentInChildren<CatAnimator>(true) != null) return characters;
		if (prefab.GetComponentInChildren<IInteractable>(true) != null
			|| prefab.GetComponentInChildren<ExtractionPoint>(true) != null
			|| prefab.GetComponentInChildren<PickupHighlight>(true) != null)
			return gameplay;
		// A lamp: a light with little or no mesh.
		if (prefab.GetComponentInChildren<Light>(true) != null && prefab.GetComponentsInChildren<Renderer>(true).Length <= 1)
			return gameplay;
		return furniture;
	}

	static void AddModelCopy(Zone zone, string name, GameObject model, string source)
	{
		if (model == null)
			return;
		zone.items.Add(new Item
		{
			name = name,
			source = source,
			character = true,
			order = 0,
			create = () =>
			{
				var copy = Object.Instantiate(model);
				copy.SetActive(true);
				return copy;
			},
		});
	}

	static void CollectMaterials(GameObject prefab, List<Material> list)
	{
		foreach (var r in prefab.GetComponentsInChildren<Renderer>(true))
			foreach (var m in r.sharedMaterials)
				if (m != null && !list.Contains(m) && IsGalleryMaterial(m))
					list.Add(m);
	}

	static bool IsGalleryMaterial(Material m)
	{
		string path = AssetDatabase.GetAssetPath(m);
		return !path.Contains("TextMesh Pro") && !m.shader.name.StartsWith("Hidden/") && !m.shader.name.StartsWith("TextMeshPro");
	}

	// One sphere per material the prefabs use (plus Assets/Material), then a Lit metallic x smoothness sweep.
	static void AddMaterialGallery(Zone zone, List<Material> used)
	{
		foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { MaterialFolder }))
		{
			var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
			if (m != null && !used.Contains(m) && IsGalleryMaterial(m))
				used.Add(m);
		}

		foreach (var m in used.OrderBy(m => m.name))
		{
			var material = m;
			zone.items.Add(new Item
			{
				name = material.name,
				source = $"{AssetDatabase.GetAssetPath(material)}  ({material.shader.name})",
				create = () => Swatch(material),
			});
		}

		var lit = Shader.Find("Universal Render Pipeline/Lit");
		if (lit == null)
			return;
		foreach (float metallic in new[] { 0f, 0.5f, 1f })
		{
			foreach (float smoothness in new[] { 0f, 0.5f, 1f })
			{
				var m = new Material(lit) { name = $"Lit M{metallic:0.0} S{smoothness:0.0}" };
				m.SetColor("_BaseColor", new Color(0.78f, 0.76f, 0.72f));
				m.SetFloat("_Metallic", metallic);
				m.SetFloat("_Smoothness", smoothness);
				m = SaveMaterial(m);
				zone.items.Add(new Item { name = m.name, source = "Generated: URP Lit sweep (metallic, smoothness)", create = () => Swatch(m) });
			}
		}

		var emissive = new Material(lit) { name = "Lit Emissive" };
		emissive.SetColor("_BaseColor", new Color(0.2f, 0.2f, 0.2f));
		emissive.SetColor("_EmissionColor", new Color(1f, 0.6f, 0.2f) * 3f);
		emissive.EnableKeyword("_EMISSION");
		emissive.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
		emissive = SaveMaterial(emissive);
		zone.items.Add(new Item { name = emissive.name, source = "Generated: URP Lit with HDR emission (bloom check)", create = () => Swatch(emissive) });
	}

	static GameObject Swatch(Material material)
	{
		var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
		sphere.transform.localScale = Vector3.one * 0.7f;
		sphere.GetComponent<Renderer>().sharedMaterial = material;
		return sphere;
	}

	static GameObject CreateShadowTestSet()
	{
		var root = new GameObject("Shadow test set");
		var white = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Shadow Test White" };
		white.SetColor("_BaseColor", new Color(0.9f, 0.9f, 0.9f));
		white.SetFloat("_Smoothness", 0.2f);
		white = SaveMaterial(white);

		void Box(string name, Vector3 position, Vector3 size, PrimitiveType type = PrimitiveType.Cube)
		{
			var go = GameObject.CreatePrimitive(type);
			go.name = name;
			go.transform.SetParent(root.transform, false);
			go.transform.localPosition = position;
			go.transform.localScale = size;
			go.GetComponent<Renderer>().sharedMaterial = white;
		}

		Box("Ground plate", new Vector3(0f, 0.01f, 0f), new Vector3(8f, 0.02f, 4f));
		Box("Cube", new Vector3(-2.5f, 0.5f, 0f), Vector3.one);
		Box("Floating cube (contact gap)", new Vector3(-0.8f, 0.55f, 0f), Vector3.one * 0.5f);
		Box("Thin pole", new Vector3(0.4f, 1.5f, -0.6f), new Vector3(0.05f, 3f, 0.05f));
		Box("Sphere", new Vector3(1.4f, 0.45f, 0.4f), Vector3.one * 0.9f, PrimitiveType.Sphere);
		Box("Thin wall (light leaks)", new Vector3(0f, 0.75f, 1.6f), new Vector3(3f, 1.5f, 0.03f));
		for (int i = 0; i < 5; i++)
			Box($"Step {i + 1}", new Vector3(3f, 0.1f + i * 0.2f, -1.2f + i * 0.5f), new Vector3(1.2f, 0.2f + i * 0.4f, 0.5f));
		return root;
	}

	// ================= LAYOUT =================

	// Lays each zone out in rows (wrapping at its max width), then packs the zones into shelves.
	// Returns the floor area the exhibits cover.
	static Rect LayOut(List<Zone> zones, Transform exhibitsRoot, Transform zoneLabels)
	{
		var plinthMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Showcase Plinth" };
		plinthMaterial.SetColor("_BaseColor", new Color(0.22f, 0.24f, 0.28f));
		plinthMaterial.SetFloat("_Smoothness", 0.35f);
		plinthMaterial = SaveMaterial(plinthMaterial);

		// Lay each zone out on its own, at the origin.
		var zoneRoots = new List<(Zone zone, Transform root, Vector2 size)>();
		foreach (var zone in zones)
		{
			var zoneRoot = new GameObject(zone.name).transform;
			zoneRoot.SetParent(exhibitsRoot, false);

			var placed = zone.items.Select(item => CreateExhibit(item, zone, zoneRoot, plinthMaterial)).ToList();

			float x = 0f, z = 0f, rowDepth = 0f, width = 0f;
			foreach (var p in placed)
			{
				if (x > 0f && x + p.width > zone.maxWidth)
				{
					z += rowDepth + zone.gap + 0.5f;
					x = 0f;
					rowDepth = 0f;
				}
				p.root.localPosition = new Vector3(x + p.width * 0.5f, 0f, z + p.depth * 0.5f);
				x += p.width + zone.gap;
				rowDepth = Mathf.Max(rowDepth, p.depth);
				width = Mathf.Max(width, x - zone.gap);
			}
			zoneRoots.Add((zone, zoneRoot, new Vector2(width, z + rowDepth)));
		}

		// Pack the zones into shelves, front (camera side, -Z) to back.
		float roomWidth = Mathf.Max(MinRoomWidth, zoneRoots.Max(r => r.size.x));
		float sx = 0f, sz = 0f, shelfDepth = 0f;
		var area = new Rect();
		bool first = true;
		foreach (var (zone, root, size) in zoneRoots)
		{
			if (sx > 0f && sx + size.x > roomWidth)
			{
				sz += shelfDepth + Aisle;
				sx = 0f;
				shelfDepth = 0f;
			}
			root.localPosition = new Vector3(sx, 0f, sz);
			CreateZoneLabel(zone.name, new Vector3(sx, 0.02f, sz - 1.4f), zoneLabels);

			var r = new Rect(sx, sz - 2f, size.x, size.y + 2f);
			area = first ? r : Rect.MinMaxRect(Mathf.Min(area.xMin, r.xMin), Mathf.Min(area.yMin, r.yMin), Mathf.Max(area.xMax, r.xMax), Mathf.Max(area.yMax, r.yMax));
			first = false;

			sx += size.x + Aisle;
			shelfDepth = Mathf.Max(shelfDepth, size.y);
		}

		// Centre everything on the origin.
		Vector3 shift = new Vector3(-area.center.x, 0f, -area.center.y);
		exhibitsRoot.position += shift;
		zoneLabels.position += shift;
		area.center = Vector2.zero;
		return area;
	}

	static Placed CreateExhibit(Item item, Zone zone, Transform parent, Material plinthMaterial)
	{
		var root = new GameObject(item.name).transform;
		root.SetParent(parent, false);

		var instance = item.create();
		instance.name = item.name;
		instance.transform.SetParent(root, false);
		// Keep the prefab's own rotation (many models stand up through a -90 X on their root).
		// Characters also turn to face the camera (the front of the room is -Z).
		Quaternion rotation = instance.transform.localRotation;
		if (item.character)
			rotation = Quaternion.Euler(0f, 180f, 0f) * rotation;
		instance.transform.SetLocalPositionAndRotation(Vector3.zero, rotation);
		ShowcaseExhibit.MakeInert(instance.transform, runtime: false);

		Bounds b = RendererBounds(instance.transform);
		bool plinth = !item.character && Mathf.Max(b.size.x, b.size.z) < 1f && b.size.y < 1.5f;
		float baseY = plinth ? PlinthHeight : 0f;

		// Characters stand on their pivot (skinned bounds aren't reliable); the rest sit on their bounds.
		Vector3 offset = new Vector3(-b.center.x, item.character ? 0f : baseY - b.min.y, -b.center.z);
		instance.transform.localPosition = offset;
		float top = item.character ? b.max.y : baseY + b.size.y;

		float width = b.size.x, depth = b.size.z;
		if (plinth)
		{
			float size = Mathf.Max(width, depth) + 0.3f;
			width = depth = size;
			var p = GameObject.CreatePrimitive(PrimitiveType.Cube);
			p.name = ShowcaseExhibit.PlinthName;
			p.transform.SetParent(root, false);
			p.transform.localPosition = new Vector3(0f, PlinthHeight * 0.5f, 0f);
			p.transform.localScale = new Vector3(size, PlinthHeight, size);
			p.GetComponent<Renderer>().sharedMaterial = plinthMaterial;
		}

		// The label may use the exhibit's width plus most of the gap, so neighbours don't overlap.
		CreateLabel(item.name, root, top + 0.3f, Mathf.Max(width, 0.4f) + zone.gap * 0.8f);

		var exhibit = root.gameObject.AddComponent<ShowcaseExhibit>();
		exhibit.displayName = item.name;
		exhibit.category = zone.name;
		exhibit.source = item.source;
		exhibit.content = instance.transform;
		exhibit.prefab = item.prefab;
		exhibit.contentLocalPosition = instance.transform.localPosition;
		exhibit.contentLocalRotation = instance.transform.localRotation;

		return new Placed { root = root, width = Mathf.Max(width, 0.4f), depth = Mathf.Max(depth, 0.4f) };
	}

	static Bounds RendererBounds(Transform root)
	{
		var bounds = new Bounds(root.position, Vector3.one * 0.3f);
		bool any = false;
		foreach (var r in root.GetComponentsInChildren<Renderer>(true))
		{
			if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer)
				continue;
			if (any) bounds.Encapsulate(r.bounds);
			else { bounds = r.bounds; any = true; }
		}
		bounds.center -= root.parent != null ? root.parent.position : Vector3.zero;
		return bounds;
	}

	static void CreateLabel(string text, Transform parent, float height, float maxWidth)
	{
		var go = new GameObject(ShowcaseExhibit.LabelName, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		go.transform.localPosition = new Vector3(0f, height, 0f);

		var tmp = go.AddComponent<TextMeshPro>();
		tmp.text = text;
		tmp.enableAutoSizing = true;   // long names shrink to fit the slot
		tmp.fontSizeMin = 0.5f;
		tmp.fontSizeMax = 2.2f;
		tmp.fontSize = 2.2f;
		tmp.alignment = TextAlignmentOptions.Bottom;
		tmp.textWrappingMode = TextWrappingModes.NoWrap;
		tmp.color = Color.white;
		ApplyLabelFont(tmp, outline: true);
		((RectTransform)go.transform).sizeDelta = new Vector2(maxWidth, 0.5f);

		// Faces the camera plane, so the text never reads mirrored.
		var billboard = go.AddComponent<Billboard>();
		var so = new SerializedObject(billboard);
		so.FindProperty("billboardType").enumValueIndex = (int)Billboard.BillboardType.CameraForward;
		so.ApplyModifiedPropertiesWithoutUndo();
	}

	static void CreateZoneLabel(string text, Vector3 position, Transform parent)
	{
		var go = new GameObject(text, typeof(RectTransform));
		go.transform.SetParent(parent, false);
		go.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));

		var tmp = go.AddComponent<TextMeshPro>();
		tmp.text = text.ToUpperInvariant();
		tmp.fontSize = 9f;
		tmp.fontStyle = FontStyles.Bold;
		tmp.characterSpacing = 8f;
		tmp.alignment = TextAlignmentOptions.BottomLeft;
		tmp.textWrappingMode = TextWrappingModes.NoWrap;
		tmp.color = new Color(0.95f, 0.7f, 0.24f, 0.9f);
		ApplyLabelFont(tmp, outline: false);
		var rect = (RectTransform)go.transform;
		rect.pivot = new Vector2(0f, 0f);
		rect.sizeDelta = new Vector2(20f, 1.2f);
	}

	static void ApplyLabelFont(TextMeshPro tmp, bool outline)
	{
		var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LabelFontPath);
		if (font == null)
			return;
		tmp.font = font;
		var material = outline ? AssetDatabase.LoadAssetAtPath<Material>(LabelMaterialPath) : null;
		if (material != null)
			tmp.fontSharedMaterial = material;
	}

	// Saves a generated material under GeneratedFolder, reusing the file (and its GUID) on rebuilds.
	static Material SaveMaterial(Material material)
	{
		if (!AssetDatabase.IsValidFolder(GeneratedFolder))
			AssetDatabase.CreateFolder(Path.GetDirectoryName(GeneratedFolder).Replace('\\', '/'), Path.GetFileName(GeneratedFolder));
		string file = string.Concat(material.name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
		string path = $"{GeneratedFolder}/{file}.mat";
		var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (existing != null)
		{
			string name = existing.name;
			EditorUtility.CopySerialized(material, existing);
			existing.name = name;
			EditorUtility.SetDirty(existing);
			return existing;
		}
		AssetDatabase.CreateAsset(material, path);
		return material;
	}

	// ================= ROOM =================

	static void BuildRoom(Rect area, Transform room, out Transform roof, out Transform ceilingLights)
	{
		var floorPrefab = LoadPrefab("Tiles/Tile_Floor");
		var wallPrefab = LoadPrefab("Tiles/Tile_Wall");
		var roofPrefab = LoadPrefab("Tiles/Tile_Roof");
		var columnPrefab = LoadPrefab("Tiles/Tile_Column");
		var lightPrefab = LoadPrefab("Tiles/Tile_CeilingLight");

		// Grow the exhibit area by the margin and snap it to the tile grid.
		int x0 = Mathf.FloorToInt((area.xMin - Margin) / Cell), x1 = Mathf.CeilToInt((area.xMax + Margin) / Cell);
		int z0 = Mathf.FloorToInt((area.yMin - FrontMargin) / Cell), z1 = Mathf.CeilToInt((area.yMax + Margin) / Cell);

		var floor = Child(room, "Floor");
		var walls = Child(room, "Walls");
		roof = Child(room, "Roof");
		ceilingLights = Child(room, "Ceiling Lights");
		float ceiling = WallHeight * WallLayers;

		for (int x = x0; x < x1; x++)
		{
			for (int z = z0; z < z1; z++)
			{
				Vector3 center = new Vector3((x + 0.5f) * Cell, 0f, (z + 0.5f) * Cell);
				Spawn(floorPrefab, center, 0f, floor);
				Spawn(roofPrefab, center + Vector3.up * (ceiling - WallHeight), 0f, roof);

				for (int layer = 0; layer < WallLayers; layer++)
				{
					Vector3 p = center + Vector3.up * (layer * WallHeight);
					// Tile_Wall is authored on the cell's south edge (yaw 0); N 180, E 270, W 90.
					if (z == z0) Spawn(wallPrefab, p, 0f, walls);
					if (z == z1 - 1) Spawn(wallPrefab, p, 180f, walls);
					if (x == x0) Spawn(wallPrefab, p, 90f, walls);
					if (x == x1 - 1) Spawn(wallPrefab, p, 270f, walls);
				}

				bool lightCell = (x - x0) % LightEvery == LightEvery / 2 && (z - z0) % LightEvery == LightEvery / 2;
				if (lightCell && lightPrefab != null)
				{
					var lamp = Spawn(lightPrefab, center + Vector3.up * ceiling, 0f, ceilingLights);
					// The tile's light is tuned for a 2.5 m ceiling; this one is twice as high.
					foreach (var l in lamp.GetComponentsInChildren<Light>(true))
					{
						l.range *= WallLayers;
						l.intensity *= WallLayers;
					}
				}
			}
		}

		// Columns in the four corners hide the wall seams.
		if (columnPrefab != null)
		{
			foreach (var corner in new[] { new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z0), new Vector2(x1, z1) })
			{
				float ox = corner.x == x0 ? -WallOutset : WallOutset;
				float oz = corner.y == z0 ? -WallOutset : WallOutset;
				for (int layer = 0; layer < WallLayers; layer++)
					Spawn(columnPrefab, new Vector3(corner.x * Cell + ox, layer * WallHeight, corner.y * Cell + oz), 0f, walls);
			}
		}

		foreach (var t in new[] { floor, walls, roof })
			foreach (var child in t.GetComponentsInChildren<Transform>(true))
				GameObjectUtility.SetStaticEditorFlags(child.gameObject, StaticEditorFlags.BatchingStatic);
	}

	static GameObject LoadPrefab(string relativePath)
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{relativePath}.prefab");
		if (prefab == null)
			Debug.LogWarning($"[Showcase] Missing prefab {relativePath}; that part of the room is skipped.");
		return prefab;
	}

	static GameObject Spawn(GameObject prefab, Vector3 position, float yaw, Transform parent)
	{
		if (prefab == null)
			return null;
		var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
		go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
		return go;
	}

	static Transform Child(Transform parent, string name)
	{
		var t = new GameObject(name).transform;
		t.SetParent(parent, false);
		return t;
	}

	// ================= LIGHTS, CAMERA =================

	static Light CreateLighting()
	{
		var sunGo = new GameObject("Sun");
		var sun = sunGo.AddComponent<Light>();
		sun.type = LightType.Directional;
		sun.color = new Color(1f, 0.95f, 0.87f);
		sun.intensity = 1.4f;
		sun.shadows = LightShadows.Soft;
		// Light travels away from the default camera, so fronts are lit and shadows fall backwards.
		sunGo.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
		sunGo.AddComponent<UniversalAdditionalLightData>();

		RenderSettings.ambientMode = AmbientMode.Trilight;
		RenderSettings.ambientSkyColor = AmbientSky;
		RenderSettings.ambientEquatorColor = AmbientEquator;
		RenderSettings.ambientGroundColor = AmbientGround;
		RenderSettings.fog = false;
		RenderSettings.fogMode = FogMode.Exponential;
		RenderSettings.fogColor = FogColor;
		RenderSettings.fogDensity = FogDensity;
		RenderSettings.skybox = null;
		RenderSettings.sun = sun;

		var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
		if (profile != null)
		{
			var volume = new GameObject("Global Volume").AddComponent<Volume>();
			volume.isGlobal = true;
			volume.sharedProfile = profile;
		}
		else
		{
			Debug.LogWarning($"[Showcase] {VolumeProfilePath} not found: no post-processing volume.");
		}
		return sun;
	}

	static ShowcaseCamera CreateCamera(Rect area)
	{
		var go = new GameObject("Showcase Camera") { tag = "MainCamera" };
		var cam = go.AddComponent<Camera>();
		cam.fieldOfView = 50f;
		cam.nearClipPlane = 0.05f;
		cam.farClipPlane = 400f;
		cam.clearFlags = CameraClearFlags.SolidColor;
		cam.backgroundColor = new Color(0.09f, 0.11f, 0.14f);
		go.AddComponent<AudioListener>();

		var data = go.AddComponent<UniversalAdditionalCameraData>();
		data.renderPostProcessing = true;
		data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

		var orbit = go.AddComponent<ShowcaseCamera>();
		orbit.pivot = Vector3.zero;
		orbit.yaw = 0f;
		orbit.pitch = 50f;
		orbit.distance = Mathf.Max(area.width, area.height) * 0.8f;
		go.transform.SetPositionAndRotation(
			orbit.pivot - Quaternion.Euler(orbit.pitch, orbit.yaw, 0f) * Vector3.forward * orbit.distance,
			Quaternion.Euler(orbit.pitch, orbit.yaw, 0f));
		return orbit;
	}

	static void CreateEventSystem()
	{
		new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
	}
}
