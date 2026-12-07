using Godot;

namespace SnowDay;

/// <summary>Small one-shot and ambient particle effects.</summary>
public static class Effects
{
	static StandardMaterial3D _puffMat;
	static Texture2D _softDot;

	/// <summary>A soft radial dot texture used by snowflakes and smoke.</summary>
	public static Texture2D SoftDot => _softDot ??= new GradientTexture2D
	{
		Width = 64,
		Height = 64,
		Fill = GradientTexture2D.FillEnum.Radial,
		FillFrom = new Vector2(0.5f, 0.5f),
		FillTo = new Vector2(1f, 0.5f),
		Gradient = new Gradient
		{
			Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.6f), new Color(1, 1, 1, 0) },
			Offsets = new[] { 0f, 0.35f, 1f },
		},
	};

	public static StandardMaterial3D BillboardMaterial(Color tint) => new()
	{
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
		Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		AlbedoTexture = SoftDot,
		AlbedoColor = tint,
		VertexColorUseAsAlbedo = true,
	};

	/// <summary>A burst of powder where a clump lands.</summary>
	public static void SnowPuff(Node parent, Vector3 pos, float size)
	{
		_puffMat ??= BillboardMaterial(new Color(1f, 1f, 1f, 0.85f));
		var fade = new Gradient
		{
			Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) },
			Offsets = new[] { 0f, 1f },
		};
		var p = new CpuParticles3D
		{
			Amount = Mathf.RoundToInt(18 * size) + 6,
			Lifetime = 0.9f,
			OneShot = true,
			Explosiveness = 0.95f,
			Direction = Vector3.Up,
			Spread = 70f,
			InitialVelocityMin = 0.6f * size,
			InitialVelocityMax = 1.8f * size,
			Gravity = new Vector3(0, -2.5f, 0),
			DampingMin = 1.5f,
			DampingMax = 3f,
			ScaleAmountMin = 0.6f,
			ScaleAmountMax = 1.4f,
			ColorRamp = fade,
			Mesh = new QuadMesh { Size = new Vector2(0.14f, 0.14f) * size, Material = _puffMat },
			EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 0.12f * size,
		};
		parent.AddChild(p);
		p.GlobalPosition = pos;
		p.Emitting = true;
		p.GetTree().CreateTimer(1.6).Timeout += p.QueueFree;
	}

	/// <summary>Gently falling snow that follows a target around.</summary>
	public static GpuParticles3D Snowfall()
	{
		var mat = new ParticleProcessMaterial
		{
			EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
			EmissionBoxExtents = new Vector3(18f, 0.5f, 18f),
			Direction = new Vector3(0.15f, -1f, 0.05f),
			Spread = 12f,
			InitialVelocityMin = 0.5f,
			InitialVelocityMax = 0.9f,
			Gravity = new Vector3(0.05f, -0.25f, 0f),
			ScaleMin = 0.5f,
			ScaleMax = 1.3f,
			TurbulenceEnabled = true,
			TurbulenceNoiseStrength = 0.6f,
			TurbulenceNoiseScale = 6f,
			TurbulenceInfluenceMin = 0.03f,
			TurbulenceInfluenceMax = 0.08f,
		};
		return new GpuParticles3D
		{
			Amount = 4000,
			Lifetime = 14f,
			Preprocess = 14f,
			ProcessMaterial = mat,
			DrawPass1 = new QuadMesh { Size = new Vector2(0.035f, 0.035f), Material = BillboardMaterial(new Color(1, 1, 1, 0.95f)) },
			VisibilityAabb = new Aabb(new Vector3(-20, -14, -20), new Vector3(40, 16, 40)),
			LocalCoords = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
	}

	/// <summary>Lazy wood smoke for the chimney.</summary>
	public static CpuParticles3D ChimneySmoke()
	{
		var fade = new Gradient
		{
			Colors = new[] { new Color(1, 1, 1, 0f), new Color(1, 1, 1, 0.45f), new Color(1, 1, 1, 0f) },
			Offsets = new[] { 0f, 0.15f, 1f },
		};
		var grow = new Curve();
		grow.AddPoint(new Vector2(0f, 0.4f));
		grow.AddPoint(new Vector2(1f, 1.6f));
		return new CpuParticles3D
		{
			Amount = 40,
			Lifetime = 7f,
			Preprocess = 7f,
			Direction = Vector3.Up,
			Spread = 8f,
			InitialVelocityMin = 0.5f,
			InitialVelocityMax = 0.8f,
			Gravity = new Vector3(0.18f, 0.05f, 0.05f),
			ScaleAmountCurve = grow,
			ColorRamp = fade,
			Mesh = new QuadMesh { Size = new Vector2(0.9f, 0.9f), Material = BillboardMaterial(new Color(0.78f, 0.78f, 0.82f, 1f)) },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
	}
}
