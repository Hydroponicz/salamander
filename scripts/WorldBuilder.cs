using Godot;

namespace SnowDay;

/// <summary>Builds the static scenery: house, paths, fences, trees, neighbours and lighting props.</summary>
public static class WorldBuilder
{
	static readonly Color WarmLight = new(1f, 0.72f, 0.42f);

	/// <summary>Footprints of solid objects, so snow can be kept out of them.</summary>
	public static readonly System.Collections.Generic.List<SnowField.Footprint> Footprints = new();

	public static void Build(Node3D root)
	{
		Footprints.Clear();
		var world = new Node3D { Name = "World" };
		root.AddChild(world);
		var snow = SnowField.SnowMaterial;

		// ---- Ground ---------------------------------------------------------
		var floor = new StaticBody3D { Name = "Floor", CollisionLayer = Layers.Ground, CollisionMask = 0 };
		floor.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });
		world.AddChild(floor);

		var lawn = Mat(new Color(0.33f, 0.36f, 0.26f), 0.95f);
		var asphalt = Mat(new Color(0.16f, 0.16f, 0.17f), 0.85f);
		var concrete = Mat(new Color(0.55f, 0.55f, 0.53f), 0.9f);

		Slab(world, SnowField.MinX, SnowField.MaxX, SnowField.MinZ, 6f, 0f, lawn);
		Slab(world, -4.5f, -0.5f, SnowField.MinZ, SnowField.StreetZ, 0.014f, asphalt);           // driveway
		Slab(world, 2.4f, 3.6f, SnowField.MinZ, 6f, 0.014f, concrete);                         // front walk
		Slab(world, SnowField.MinX, -4.5f, 6f, SnowField.StreetZ, 0.012f, concrete);           // sidewalk
		Slab(world, -0.5f, SnowField.MaxX, 6f, SnowField.StreetZ, 0.012f, concrete);
		Slab(world, -120f, 120f, SnowField.StreetZ, 15f, 0f, asphalt);                          // street
		Box(world, new Vector3(0, 0.03f, 15.05f), new Vector3(240f, 0.06f, 0.15f), concrete);  // far curb

		// Snow beyond the yard. Its top sits just under the yard's average depth so seams vanish.
		const float Far = 0.24f;
		Slab(world, -120f, SnowField.MinX, -120f, SnowField.StreetZ, Far, snow, bottom: -0.5f);
		Slab(world, SnowField.MaxX, 120f, -120f, SnowField.StreetZ, Far, snow, bottom: -0.5f);
		Slab(world, SnowField.MinX, SnowField.MaxX, -120f, SnowField.MinZ, Far, snow, bottom: -0.5f);
		Slab(world, -120f, 120f, 15.1f, 120f, Far, snow, bottom: -0.5f);
		// A plowed bank along the far side of the street.
		for (int i = -14; i <= 14; i++)
			Mound(world, new Vector3(i * 2.1f + 0.6f * Mathf.Sin(i * 1.7f), Far, 15.6f), new Vector3(2.6f, 0.55f + 0.15f * Mathf.Sin(i * 2.3f), 1.1f), snow);

		// ---- Our house -----------------------------------------------------
		BuildHouse(world, new Vector3(0, 0, -11f), 12f, 8f, facing: 1f, snow, frontDoorX: 3f, garageX: -2.5f, chimneyX: 3.6f, porch: true);

		// ---- Neighbours across the street ------------------------------------
		BuildHouse(world, new Vector3(-15f, Far, 26f), 10f, 8f, facing: -1f, snow, frontDoorX: -2f, garageX: 2.5f, chimneyX: -3f, porch: false,
			wall: new Color(0.42f, 0.5f, 0.6f));
		BuildHouse(world, new Vector3(2f, Far, 27f), 11f, 8f, facing: -1f, snow, frontDoorX: 2.5f, garageX: -2.5f, chimneyX: 2f, porch: false,
			wall: new Color(0.73f, 0.66f, 0.52f));
		BuildHouse(world, new Vector3(19f, Far, 26f), 10f, 8f, facing: -1f, snow, frontDoorX: 0f, garageX: 99f, chimneyX: -2.5f, porch: false,
			wall: new Color(0.55f, 0.34f, 0.3f));
		// Glimpses of the houses next door.
		BuildHouse(world, new Vector3(-24f, Far, -9f), 10f, 9f, facing: 1f, snow, frontDoorX: 2f, garageX: -2f, chimneyX: 2f, porch: false,
			wall: new Color(0.6f, 0.62f, 0.58f));
		BuildHouse(world, new Vector3(25f, Far, -8f), 10f, 9f, facing: 1f, snow, frontDoorX: -2f, garageX: 2f, chimneyX: -2f, porch: false,
			wall: new Color(0.47f, 0.52f, 0.44f));

		// ---- Fences ----------------------------------------------------------
		var fenceMat = Mat(new Color(0.88f, 0.86f, 0.8f), 0.7f);
		Fence(world, new Vector3(SnowField.MinX + 0.1f, 0, -7f), new Vector3(SnowField.MinX + 0.1f, 0, 5.6f), fenceMat, snow);
		Fence(world, new Vector3(SnowField.MaxX - 0.1f, 0, -7f), new Vector3(SnowField.MaxX - 0.1f, 0, 5.6f), fenceMat, snow);
		Fence(world, new Vector3(SnowField.MinX + 0.1f, 0, -7f), new Vector3(-6.2f, 0, -7f), fenceMat, snow);
		Fence(world, new Vector3(6.2f, 0, -7f), new Vector3(SnowField.MaxX - 0.1f, 0, -7f), fenceMat, snow);

		// ---- Trees -------------------------------------------------------------
		var rng = new RandomNumberGenerator { Seed = 7 };
		Pine(world, new Vector3(-9.5f, 0, -3.5f), 1.15f, snow);
		Pine(world, new Vector3(-10.8f, 0, 1.5f), 0.9f, snow);
		Pine(world, new Vector3(9.8f, 0, -4.2f), 1.25f, snow);
		Pine(world, new Vector3(11f, 0, 2.8f), 0.8f, snow);
		for (int i = 0; i < 70; i++)
		{
			float a = rng.RandfRange(0, Mathf.Tau);
			float d = rng.RandfRange(34f, 75f);
			var p = new Vector3(Mathf.Cos(a) * d, Far, Mathf.Sin(a) * d);
			if (p.Z > 9f && p.Z < 40f && Mathf.Abs(p.X) < 30f) continue; // keep the street view open
			Pine(world, p, rng.RandfRange(1.1f, 2.2f), snow);
		}
		for (int i = 0; i < 6; i++)
			Pine(world, new Vector3(-30f + i * 12f + rng.RandfRange(-2, 2), Far, 33f + rng.RandfRange(0, 4)), rng.RandfRange(1f, 1.6f), snow);

		// ---- Yard props --------------------------------------------------------
		LampPost(world, new Vector3(6.2f, 0, 5.6f));
		Mailbox(world, new Vector3(-5.1f, 0, 5.6f));
		Snowman(world, new Vector3(7.2f, 0.2f, 0.5f));

		// ---- Invisible walls keep you in the yard and on our side of the street.
		Wall(world, new Vector3(SnowField.MinX + 0.4f, 1, 2.5f), new Vector3(0.2f, 4, 19f));
		Wall(world, new Vector3(SnowField.MaxX - 0.4f, 1, 2.5f), new Vector3(0.2f, 4, 19f));
		Wall(world, new Vector3(0, 1, SnowField.MinZ + 0.35f), new Vector3(26f, 4, 0.2f));
		Wall(world, new Vector3(0, 1, 11.2f), new Vector3(26f, 4, 0.2f));
	}

	// ======================================================================== helpers

	public static StandardMaterial3D Mat(Color c, float rough = 0.8f) => new() { AlbedoColor = c, Roughness = rough };

	static StandardMaterial3D Glow(Color c, float energy) => new()
	{
		AlbedoColor = c,
		EmissionEnabled = true,
		Emission = c,
		EmissionEnergyMultiplier = energy,
	};

	static MeshInstance3D Box(Node3D parent, Vector3 center, Vector3 size, Material mat, float rotY = 0f)
	{
		var mi = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = center, Rotation = new Vector3(0, rotY, 0) };
		parent.AddChild(mi);
		return mi;
	}

	static void Solid(Node3D parent, Vector3 center, Vector3 size, float rotY = 0f)
	{
		var body = new StaticBody3D { Position = center, Rotation = new Vector3(0, rotY, 0), CollisionLayer = Layers.Props, CollisionMask = 0 };
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
		parent.AddChild(body);
		RecordBox(body, size);
	}

	static void Wall(Node3D parent, Vector3 center, Vector3 size)
	{
		var body = new StaticBody3D { Position = center, CollisionLayer = Layers.Bounds, CollisionMask = 0 };
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
		parent.AddChild(body);
	}

	/// <summary>Remember the ground footprint of a box collider (bodies must already be in the tree).</summary>
	static void RecordBox(Node3D body, Vector3 size)
	{
		var t = body.GlobalTransform;
		Vector3 ax = t.Basis.X.Normalized();
		Footprints.Add(new SnowField.Footprint
		{
			Center = new Vector2(t.Origin.X, t.Origin.Z),
			AxisX = new Vector2(ax.X, ax.Z).Normalized(),
			HalfSize = new Vector2(size.X, size.Z) / 2f,
		});
	}

	static void RecordCircle(Vector3 center, float radius) =>
		Footprints.Add(new SnowField.Footprint { Center = new Vector2(center.X, center.Z), Radius = radius });

	/// <summary>A flat slab with its top at <paramref name="top"/>.</summary>
	static void Slab(Node3D parent, float x0, float x1, float z0, float z1, float top, Material mat, float bottom = -0.2f)
	{
		Box(parent, new Vector3((x0 + x1) / 2f, (top + bottom) / 2f, (z0 + z1) / 2f),
			new Vector3(x1 - x0, top - bottom, z1 - z0), mat);
	}

	static void Mound(Node3D parent, Vector3 basePos, Vector3 size, Material mat)
	{
		var mi = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 16, Rings = 8 },
			MaterialOverride = mat,
			Position = basePos,
			Scale = size,
		};
		parent.AddChild(mi);
	}

	static MeshInstance3D Cyl(Node3D parent, Vector3 center, float rTop, float rBottom, float height, Material mat, int segments = 16)
	{
		var mi = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = rTop, BottomRadius = rBottom, Height = height, RadialSegments = segments },
			MaterialOverride = mat,
			Position = center,
		};
		parent.AddChild(mi);
		return mi;
	}

	static void BuildHouse(Node3D parent, Vector3 center, float width, float depth, float facing, Material snow,
		float frontDoorX, float garageX, float chimneyX, bool porch, Color? wall = null)
	{
		var house = new Node3D { Position = center, Rotation = new Vector3(0, facing > 0 ? 0 : Mathf.Pi, 0) };
		parent.AddChild(house);

		const float WallH = 3.2f, RoofH = 2.1f;
		var wallMat = Mat(wall ?? new Color(0.36f, 0.42f, 0.52f), 0.85f);
		var trim = Mat(new Color(0.93f, 0.92f, 0.88f), 0.7f);
		var roof = Mat(new Color(0.25f, 0.22f, 0.22f), 0.8f);
		var window = Glow(WarmLight, 2.2f);
		float front = depth / 2f;

		Box(house, new Vector3(0, WallH / 2f, 0), new Vector3(width, WallH, depth), wallMat);
		Solid(house, new Vector3(0, WallH / 2f, 0), new Vector3(width, WallH, depth));
		Box(house, new Vector3(0, 0.15f, 0), new Vector3(width + 0.1f, 0.3f, depth + 0.1f), Mat(new Color(0.45f, 0.44f, 0.42f)));

		// Roof with a thick blanket of snow; ridge runs left-right.
		var roofMesh = new MeshInstance3D
		{
			Mesh = new PrismMesh { Size = new Vector3(depth + 0.9f, RoofH, width + 0.8f), LeftToRight = 0.5f },
			MaterialOverride = roof,
			Position = new Vector3(0, WallH + RoofH / 2f, 0),
			Rotation = new Vector3(0, Mathf.Pi / 2f, 0),
		};
		house.AddChild(roofMesh);
		var roofSnow = new MeshInstance3D
		{
			Mesh = new PrismMesh { Size = new Vector3(depth + 0.85f, RoofH, width + 0.6f), LeftToRight = 0.5f },
			MaterialOverride = snow,
			Position = new Vector3(0, WallH + RoofH / 2f + 0.14f, 0),
			Rotation = new Vector3(0, Mathf.Pi / 2f, 0),
		};
		house.AddChild(roofSnow);

		// Chimney with smoke.
		Box(house, new Vector3(chimneyX, WallH + RoofH, -depth * 0.15f), new Vector3(0.8f, 2.2f, 0.8f), Mat(new Color(0.5f, 0.27f, 0.22f)));
		Box(house, new Vector3(chimneyX, WallH + RoofH + 1.13f, -depth * 0.15f), new Vector3(0.9f, 0.08f, 0.9f), snow);
		var smoke = Effects.ChimneySmoke();
		house.AddChild(smoke);
		smoke.Position = new Vector3(chimneyX, WallH + RoofH + 1.2f, -depth * 0.15f);

		// Garage door.
		if (Mathf.Abs(garageX) < width / 2f)
		{
			Box(house, new Vector3(garageX, 1.2f, front + 0.02f), new Vector3(3.6f, 2.4f, 0.06f), trim);
			for (int i = 0; i < 4; i++)
				Box(house, new Vector3(garageX, 0.3f + i * 0.6f, front + 0.06f), new Vector3(3.5f, 0.03f, 0.03f), Mat(new Color(0.8f, 0.8f, 0.77f)));
			for (int i = 0; i < 4; i++)
				Box(house, new Vector3(garageX - 1.2f + i * 0.8f, 2.05f, front + 0.06f), new Vector3(0.5f, 0.22f, 0.02f), window);
		}

		// Front door, porch light, windows.
		Box(house, new Vector3(frontDoorX, 1.05f, front + 0.03f), new Vector3(1.0f, 2.1f, 0.06f), Mat(new Color(0.48f, 0.12f, 0.12f), 0.5f));
		Box(house, new Vector3(frontDoorX, 1.05f, front + 0.015f), new Vector3(1.2f, 2.25f, 0.04f), trim);
		Box(house, new Vector3(frontDoorX, 1.55f, front + 0.065f), new Vector3(0.3f, 0.4f, 0.02f), window);
		// Wreath.
		var wreath = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.14f, OuterRadius = 0.22f, Rings = 16, RingSegments = 8 },
			MaterialOverride = Mat(new Color(0.12f, 0.3f, 0.16f)),
			Position = new Vector3(frontDoorX, 1.55f, front + 0.1f),
			Rotation = new Vector3(Mathf.Pi / 2f, 0, 0),
		};
		house.AddChild(wreath);
		Box(house, new Vector3(frontDoorX, 1.36f, front + 0.12f), new Vector3(0.1f, 0.08f, 0.04f), Mat(new Color(0.75f, 0.1f, 0.1f)));

		if (porch)
		{
			var porchLight = new OmniLight3D { LightColor = WarmLight, LightEnergy = 1.6f, OmniRange = 5.5f, Position = new Vector3(frontDoorX + 0.85f, 2.2f, front + 0.4f) };
			house.AddChild(porchLight);
			Box(house, new Vector3(frontDoorX + 0.85f, 2.2f, front + 0.08f), new Vector3(0.14f, 0.22f, 0.14f), Glow(WarmLight, 3f));
		}

		for (int side = 0; side < 3; side++)
		{
			float wx = side switch { 0 => frontDoorX + 2.1f, 1 => frontDoorX - 2.1f, _ => 0f };
			if (Mathf.Abs(wx) > width / 2f - 0.8f || Mathf.Abs(wx - garageX) < 2.4f || Mathf.Abs(wx - frontDoorX) < 1.2f) continue;
			Window(house, new Vector3(wx, 1.6f, front), window, trim, snow);
		}
		// Upstairs-ish dormer-free attic window glow in the gable ends.
		Window(house, new Vector3(-width / 2f, 1.6f, 0), window, trim, snow, sideways: true);
		Window(house, new Vector3(width / 2f, 1.6f, 0), window, trim, snow, sideways: true);

		// Icicles along the front eave.
		var ice = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.93f, 1f, 0.75f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f, Metallic = 0.1f };
		var rng = new RandomNumberGenerator { Seed = (ulong)Mathf.Abs(center.X * 100f + 7f * center.Z + 1000f) };
		for (float x = -width / 2f + 0.3f; x < width / 2f; x += rng.RandfRange(0.25f, 0.6f))
		{
			float len = rng.RandfRange(0.12f, 0.45f);
			var ic = new MeshInstance3D
			{
				Mesh = new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0f, Height = len, RadialSegments = 6 },
				MaterialOverride = ice,
				Position = new Vector3(x, WallH + 0.02f - len / 2f, front + 0.42f),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			house.AddChild(ic);
		}
	}

	static void Window(Node3D house, Vector3 pos, Material glow, Material trim, Material snow, bool sideways = false)
	{
		var w = new Node3D { Position = pos, Rotation = new Vector3(0, sideways ? (pos.X > 0 ? Mathf.Pi / 2f : -Mathf.Pi / 2f) : 0, 0) };
		house.AddChild(w);
		Box(w, new Vector3(0, 0, 0.02f), new Vector3(1.4f, 1.15f, 0.04f), trim);
		Box(w, new Vector3(0, 0, 0.045f), new Vector3(1.2f, 0.95f, 0.02f), glow);
		Box(w, new Vector3(0, 0, 0.06f), new Vector3(0.05f, 0.95f, 0.02f), trim);
		Box(w, new Vector3(0, 0, 0.06f), new Vector3(1.2f, 0.05f, 0.02f), trim);
		Box(w, new Vector3(0, -0.62f, 0.1f), new Vector3(1.5f, 0.06f, 0.18f), trim);
		Box(w, new Vector3(0, -0.56f, 0.1f), new Vector3(1.45f, 0.07f, 0.16f), snow);
		var spill = new OmniLight3D { LightColor = new Color(1f, 0.7f, 0.4f), LightEnergy = 0.7f, OmniRange = 3.5f, Position = new Vector3(0, 0, 0.6f) };
		w.AddChild(spill);
	}

	static void Fence(Node3D parent, Vector3 a, Vector3 b, Material wood, Material snow)
	{
		float len = a.DistanceTo(b);
		Vector3 dir = (b - a).Normalized();
		float rot = Mathf.Atan2(dir.X, dir.Z);
		int posts = Mathf.Max(1, Mathf.RoundToInt(len / 2f));
		for (int i = 0; i <= posts; i++)
		{
			var p = a + dir * (len * i / posts);
			Box(parent, p + new Vector3(0, 0.6f, 0), new Vector3(0.12f, 1.2f, 0.12f), wood, rot);
			Box(parent, p + new Vector3(0, 1.23f, 0), new Vector3(0.15f, 0.07f, 0.15f), snow, rot);
		}
		var mid = (a + b) / 2f;
		foreach (float y in new[] { 0.45f, 0.95f })
		{
			Box(parent, mid + new Vector3(0, y, 0), new Vector3(0.05f, 0.1f, len), wood, rot);
			Box(parent, mid + new Vector3(0, y + 0.07f, 0), new Vector3(0.06f, 0.04f, len), snow, rot);
		}
		// Pickets.
		var pickets = new MultiMeshInstance3D { MaterialOverride = wood };
		int count = Mathf.RoundToInt(len / 0.22f);
		var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = new Vector3(0.025f, 1.05f, 0.09f) }, InstanceCount = count };
		for (int i = 0; i < count; i++)
		{
			var p = a + dir * (len * (i + 0.5f) / count) + new Vector3(0, 0.55f, 0) + new Vector3(dir.Z, 0, -dir.X) * 0.04f;
			mm.SetInstanceTransform(i, new Transform3D(new Basis(Vector3.Up, rot), p));
		}
		pickets.Multimesh = mm;
		parent.AddChild(pickets);
		var body = new StaticBody3D { Position = mid + new Vector3(0, 0.6f, 0), Rotation = new Vector3(0, rot, 0), CollisionLayer = Layers.Props, CollisionMask = 0 };
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.2f, 1.2f, len) } });
		parent.AddChild(body);
		RecordBox(body, new Vector3(0.2f, 1.2f, len));
	}

	static StandardMaterial3D _needles, _bark;

	static void Pine(Node3D parent, Vector3 basePos, float scale, Material snow)
	{
		_needles ??= Mat(new Color(0.13f, 0.27f, 0.2f), 0.9f);
		_bark ??= Mat(new Color(0.3f, 0.21f, 0.15f), 0.9f);
		var tree = new Node3D { Position = basePos, Scale = Vector3.One * scale, Rotation = new Vector3(0, basePos.X * 1.3f, 0) };
		parent.AddChild(tree);
		Cyl(tree, new Vector3(0, 0.6f, 0), 0.12f, 0.16f, 1.2f, _bark, 8);
		float y = 0.8f;
		float r = 1.45f;
		for (int i = 0; i < 4; i++)
		{
			float h = 1.5f - i * 0.15f;
			Cyl(tree, new Vector3(0, y + h / 2f, 0), 0f, r, h, _needles, 12);
			Cyl(tree, new Vector3(0, y + h * 0.76f + 0.02f, 0), 0f, r * 0.52f, h * 0.48f, snow, 12);
			y += h * 0.55f;
			r *= 0.74f;
		}
		if (basePos.Y < 0.1f)
		{
			var body = new StaticBody3D { Position = basePos + new Vector3(0, 1, 0), CollisionLayer = Layers.Props, CollisionMask = 0 };
			body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.2f * scale, Height = 2f } });
			parent.AddChild(body);
			RecordCircle(basePos, 0.2f * scale);
		}
	}

	static void LampPost(Node3D parent, Vector3 basePos)
	{
		var iron = Mat(new Color(0.1f, 0.1f, 0.11f), 0.5f);
		Cyl(parent, basePos + new Vector3(0, 1.4f, 0), 0.05f, 0.07f, 2.8f, iron, 10);
		Box(parent, basePos + new Vector3(0, 3.0f, 0), new Vector3(0.36f, 0.42f, 0.36f), Glow(WarmLight, 4f));
		Cyl(parent, basePos + new Vector3(0, 3.27f, 0), 0f, 0.3f, 0.16f, iron, 4);
		Cyl(parent, basePos + new Vector3(0, 3.38f, 0), 0f, 0.22f, 0.1f, SnowField.SnowMaterial, 8);
		parent.AddChild(new OmniLight3D { LightColor = WarmLight, LightEnergy = 2.2f, OmniRange = 8f, Position = basePos + new Vector3(0, 2.9f, 0), ShadowEnabled = false });
		Solid(parent, basePos + new Vector3(0, 1.4f, 0), new Vector3(0.2f, 2.8f, 0.2f));
	}

	static void Mailbox(Node3D parent, Vector3 basePos)
	{
		var wood = Mat(new Color(0.4f, 0.28f, 0.18f));
		Box(parent, basePos + new Vector3(0, 0.55f, 0), new Vector3(0.1f, 1.1f, 0.1f), wood);
		Box(parent, basePos + new Vector3(0, 1.2f, 0), new Vector3(0.24f, 0.24f, 0.5f), Mat(new Color(0.2f, 0.3f, 0.5f), 0.45f));
		Box(parent, basePos + new Vector3(0, 1.35f, 0), new Vector3(0.22f, 0.07f, 0.48f), SnowField.SnowMaterial);
		Box(parent, basePos + new Vector3(0.14f, 1.32f, -0.1f), new Vector3(0.02f, 0.2f, 0.06f), Mat(new Color(0.8f, 0.15f, 0.12f)));
		Solid(parent, basePos + new Vector3(0, 0.6f, 0), new Vector3(0.3f, 1.2f, 0.5f));
	}

	static void Snowman(Node3D parent, Vector3 basePos)
	{
		var snow = SnowField.SnowMaterial;
		var coal = Mat(new Color(0.05f, 0.05f, 0.06f), 0.6f);
		var man = new Node3D { Position = basePos, Rotation = new Vector3(0, -0.6f, 0) };
		parent.AddChild(man);
		Sphere(man, new Vector3(0, 0.35f, 0), 0.5f, snow);
		Sphere(man, new Vector3(0, 1.0f, 0), 0.36f, snow);
		Sphere(man, new Vector3(0, 1.5f, 0), 0.25f, snow);
		Sphere(man, new Vector3(-0.08f, 1.56f, 0.22f), 0.03f, coal);
		Sphere(man, new Vector3(0.08f, 1.56f, 0.22f), 0.03f, coal);
		for (int i = 0; i < 3; i++) Sphere(man, new Vector3(0, 0.9f + i * 0.15f, 0.34f - Mathf.Abs(i - 1) * 0.02f), 0.035f, coal);
		var nose = Cyl(man, new Vector3(0, 1.5f, 0.32f), 0f, 0.035f, 0.2f, Mat(new Color(0.95f, 0.45f, 0.1f)), 8);
		nose.Rotation = new Vector3(Mathf.Pi / 2f, 0, 0);
		var scarf = Mat(new Color(0.75f, 0.18f, 0.2f), 0.9f);
		Cyl(man, new Vector3(0, 1.3f, 0), 0.24f, 0.27f, 0.09f, scarf, 16);
		Box(man, new Vector3(0.14f, 1.12f, 0.2f), new Vector3(0.1f, 0.3f, 0.04f), scarf).Rotation = new Vector3(0.2f, 0, 0.15f);
		var hat = Mat(new Color(0.12f, 0.12f, 0.15f));
		Cyl(man, new Vector3(0, 1.72f, 0), 0.25f, 0.25f, 0.03f, hat, 16);
		Cyl(man, new Vector3(0, 1.86f, 0), 0.16f, 0.17f, 0.26f, hat, 16);
		var arm = Mat(new Color(0.3f, 0.2f, 0.12f));
		Cyl(man, new Vector3(0.5f, 1.12f, 0), 0.015f, 0.025f, 0.6f, arm, 6).Rotation = new Vector3(0, 0, 1.1f);
		Cyl(man, new Vector3(-0.5f, 1.15f, 0), 0.015f, 0.025f, 0.6f, arm, 6).Rotation = new Vector3(0, 0, -0.9f);
		var body = new StaticBody3D { Position = basePos + new Vector3(0, 0.6f, 0), CollisionLayer = Layers.Props, CollisionMask = 0 };
		body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.45f, Height = 1.6f } });
		parent.AddChild(body);
		RecordCircle(basePos, 0.45f);
	}

	static void Sphere(Node3D parent, Vector3 pos, float r, Material mat)
	{
		parent.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = r, Height = r * 2f }, MaterialOverride = mat, Position = pos });
	}
}
