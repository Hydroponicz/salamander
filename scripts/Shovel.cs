using Godot;

namespace SnowDay;

/// <summary>
/// The first-person shovel: hold to lower the blade and scrape, release a toss to fling the load.
/// Lives under the camera as a view model; the actual scraping happens on the ground in front of
/// the player.
/// </summary>
public partial class Shovel : Node3D
{
	public Player Player;
	public SnowField Field;
	public Ambience Audio;

	public const float Capacity = 0.045f;   // m³ the blade holds before it starts pushing a berm
	const float BladeHalfWidth = 0.29f;
	const float BladeHalfDepth = 0.09f;
	const float MinReach = 0.75f, MaxReach = 2.1f;

	public const float MaxPush = 0.3f;       // m³ of pushed snow before it spills off the sides
	const float SpillPerMetre = 0.22f;       // fraction of the pushed pile shed per metre walked

	public float Load { get; private set; }
	/// <summary>Snow being pushed ahead of the blade once it is full.</summary>
	public float Push { get; private set; }
	public float PushFraction => Mathf.Clamp(Push / MaxPush, 0f, 1f);
	public float LoadFraction => Mathf.Clamp(Load / Capacity, 0f, 1f);
	public bool Scraping { get; private set; }
	public bool ForceScrape;   // used by the debug/screenshot tools

	static readonly Vector3 IdlePos = new(0.33f, -0.30f, -0.30f);
	static readonly Vector3 IdleRot = new(Mathf.DegToRad(-17f), Mathf.DegToRad(9f), Mathf.DegToRad(-5f));
	static readonly Vector3 ScrapePos = new(0.16f, -0.36f, -0.36f);
	static readonly Vector3 ScrapeRot = new(Mathf.DegToRad(-19f), Mathf.DegToRad(5f), Mathf.DegToRad(-2f));

	Node3D _pivot;
	Node3D _blade;
	Node3D _bladeTip;
	MeshInstance3D _loadMesh;
	float _scrapeBlend;
	float _tossT = 1f;
	float _cooldown;
	float _intensity;
	Vector2 _sway;
	float _jiggleT;
	float _rumbleTimer;

	// Pushed pile: drawn as one smooth mound that rides ahead of the blade, and only written
	// into the snow field when you stop pushing, so it never jitters cell by cell.
	MeshInstance3D _mound;
	float _pushShown;
	Vector3 _moundPos;
	float _moundLift;
	Vector3 _scrapeCenter;
	bool _scrapeCenterValid;
	Vector3 _tipInScrapePose;
	readonly RandomNumberGenerator _rng = new();

	public override void _Ready()
	{
		_rng.Randomize();
		_pivot = new Node3D();
		AddChild(_pivot);

		var wood = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.42f, 0.24f), Roughness = 0.65f };
		var grip = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.5f };
		var plastic = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.2f, 0.17f), Roughness = 0.42f };
		var metal = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.74f, 0.78f), Metallic = 0.85f, Roughness = 0.3f };
		var snow = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.97f, 1f), Roughness = 0.9f };

		// Shaft runs from the grip at the pivot down along -Z.
		Part(_pivot, new CylinderMesh { TopRadius = 0.017f, BottomRadius = 0.017f, Height = 0.95f, RadialSegments = 12 },
			wood, new Vector3(0, 0, -0.475f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.13f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.02f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.11f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.09f), new Vector3(0, 0, Mathf.Pi / 2f));

		_blade = new Node3D { Position = new Vector3(0, 0, -0.95f), Rotation = new Vector3(Mathf.DegToRad(14f), 0, 0) };
		_pivot.AddChild(_blade);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.022f, 0.4f) }, plastic, new Vector3(0, -0.02f, -0.18f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.15f, 0.022f) }, plastic, new Vector3(0, 0.05f, 0.01f), new Vector3(Mathf.DegToRad(-12f), 0, 0));
		Part(_blade, new BoxMesh { Size = new Vector3(0.022f, 0.08f, 0.38f) }, plastic, new Vector3(-0.25f, 0.015f, -0.17f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.022f, 0.08f, 0.38f) }, plastic, new Vector3(0.25f, 0.015f, -0.17f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.012f, 0.035f) }, metal, new Vector3(0, -0.026f, -0.39f), Vector3.Zero);
		Part(_blade, new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.03f, Height = 0.12f, RadialSegments = 12 },
			plastic, new Vector3(0, 0.02f, 0.05f), new Vector3(Mathf.Pi / 2f, 0, 0));

		_bladeTip = new Node3D { Position = new Vector3(0, -0.03f, -0.22f) };
		_blade.AddChild(_bladeTip);

		_loadMesh = Part(_blade, new SphereMesh { Radius = 0.25f, Height = 0.25f, IsHemisphere = true, RadialSegments = 16, Rings = 6 },
			snow, new Vector3(0, -0.01f, -0.2f), Vector3.Zero);
		_loadMesh.Visible = false;

		// Where the blade tip sits, relative to the camera, in the steady scraping pose.
		_tipInScrapePose = (new Transform3D(Basis.FromEuler(ScrapeRot), ScrapePos) * _blade.Transform * _bladeTip.Transform).Origin;

		_mound = new MeshInstance3D
		{
			TopLevel = true,
			Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 24, Rings = 12 },
			MaterialOverride = SnowField.SnowMaterial,
			Visible = false,
		};
		AddChild(_mound);

		Apply(0f);
	}

	static MeshInstance3D Part(Node3D parent, Mesh mesh, Material mat, Vector3 pos, Vector3 rot)
	{
		var mi = new MeshInstance3D
		{
			Mesh = mesh,
			MaterialOverride = mat,
			Position = pos,
			Rotation = rot,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		parent.AddChild(mi);
		return mi;
	}

	public void AddSway(Vector2 mouseDelta)
	{
		_sway += mouseDelta * 0.00035f;
		_sway = _sway.Clamp(new Vector2(-0.06f, -0.06f), new Vector2(0.06f, 0.06f));
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_cooldown -= dt;

		bool want = (ForceScrape || (Player.InputEnabled && Input.IsActionPressed("scrape"))) && _tossT >= 1f;
		Scraping = want;
		_scrapeBlend = Mathf.MoveToward(_scrapeBlend, want ? 1f : 0f, dt * 6f);

		float target = 0f;
		if (want && _scrapeBlend > 0.6f)
		{
			Vector3 fwd = Player.FlatForward;
			Vector3 right = Player.FlatRight;
			Vector3 aim = BladeGroundPoint();
			Vector3 prev = _scrapeCenter;
			_scrapeCenter = _scrapeCenterValid ? _scrapeCenter.Lerp(aim, 1f - Mathf.Exp(-18f * dt)) : aim;
			float travel = _scrapeCenterValid ? prev.DistanceTo(_scrapeCenter) : 0f;
			_scrapeCenterValid = true;
			Vector3 center = _scrapeCenter;

			// Fill the blade first; anything more gets pushed along in front of it.
			float moved = Field.Scrape(center, fwd, BladeHalfWidth, BladeHalfDepth);
			float onBlade = Mathf.Min(moved, Mathf.Max(0f, Capacity - Load));
			Load += onBlade;
			Push += moved - onBlade;

			// A pushed pile sheds snow off both ends of the blade as you walk, leaving soft ridges.
			if (Push > 0.002f)
			{
				float spill = Push * Mathf.Min(1f, SpillPerMetre * travel) + Mathf.Max(0f, Push - MaxPush);
				if (spill > 1e-5f)
				{
					Push -= spill;
					float side = BladeHalfWidth + 0.27f;
					Field.Deposit(center + right * side + fwd * 0.05f, spill * 0.5f, 0.13f);
					Field.Deposit(center - right * side + fwd * 0.05f, spill * 0.5f, 0.13f);
				}
			}

			float speed = new Vector2(Player.Velocity.X, Player.Velocity.Z).Length();
			target = Mathf.Clamp(moved / dt / 0.025f, 0f, 1f) * 0.75f
				+ Mathf.Clamp(speed / 2.5f, 0f, 1f) * (0.2f + 0.3f * PushFraction);
		}
		else
		{
			_scrapeCenterValid = false;
			DropPush();
		}
		UpdateMound(dt);
		_intensity = Mathf.Lerp(_intensity, target, 1f - Mathf.Exp(-14f * dt));
		Audio?.SetScrape(_intensity);

		if (Player.InputEnabled && Input.IsActionJustPressed("toss") && _cooldown <= 0f)
			Toss();

		// Soft haptics on a gamepad: a gentle grainy hum while the blade bites into snow.
		_rumbleTimer -= dt;
		if (GameState.UsingController && Player.InputEnabled && _intensity > 0.05f && _rumbleTimer <= 0f)
		{
			_rumbleTimer = 0.09f;
			Rumble(0.08f + 0.3f * _intensity, 0.1f * _intensity + 0.15f * LoadFraction * _intensity, 0.12f);
		}
	}

	/// <summary>
	/// Where the blade appears to touch the ground: project the on-screen blade from the camera onto
	/// the ground, so you scrape exactly what you see the shovel over.
	/// </summary>
	/// <remarks>
	/// Uses the steady scraping pose rather than the animated shovel, so head bob, sway and
	/// the scraping rumble don't make the blade wander over the ground.
	/// </remarks>
	Vector3 BladeGroundPoint()
	{
		Vector3 feet = Player.GlobalPosition;
		Vector3 cam = Player.Camera.GlobalPosition;
		Vector3 d = Player.Camera.GlobalTransform * _tipInScrapePose - cam;
		Vector3 offset;
		if (d.Y < -0.05f)
		{
			Vector3 hit = cam + d * (-(cam.Y - feet.Y) / d.Y);
			offset = hit - feet;
			offset.Y = 0f;
		}
		else offset = Player.FlatForward * MaxReach;
		float len = offset.Length();
		if (len < 0.001f) offset = Player.FlatForward * MinReach;
		else offset *= Mathf.Clamp(len, MinReach, MaxReach) / len;
		return feet + offset;
	}

	/// <summary>Size of the pushed mound for a given volume: half-ellipsoid semi-axes (side, up, forward).</summary>
	static Vector3 MoundRadii(float volume)
	{
		float side = Mathf.Clamp(0.3f + Mathf.Pow(volume, 1f / 3f) * 0.45f, 0.3f, 0.62f);
		float forward = Mathf.Sqrt(volume / (2f / 3f * Mathf.Pi * side * 0.65f));
		return new Vector3(side, forward * 0.65f, forward);
	}

	void UpdateMound(float dt)
	{
		_pushShown = Mathf.Lerp(_pushShown, Push, 1f - Mathf.Exp(-12f * dt));
		bool show = _pushShown > 0.002f && _scrapeCenterValid;
		_mound.Visible = show;
		if (!show) return;

		Vector3 fwd = Player.FlatForward;
		Vector3 r = MoundRadii(_pushShown);
		_moundPos = _scrapeCenter + fwd * (BladeHalfDepth + r.Z * 0.7f);
		// Ride up over the untouched snow ahead rather than sinking into it.
		float ahead = Field.DepthAt(_moundPos + fwd * r.Z * 0.5f);
		_moundLift = Mathf.Lerp(_moundLift, ahead * 0.55f, 1f - Mathf.Exp(-10f * dt));
		_mound.GlobalTransform = new Transform3D(
			new Basis(Vector3.Up, Mathf.Atan2(fwd.X, fwd.Z)) * Basis.FromScale(r * 2f),
			new Vector3(_moundPos.X, _moundLift - 0.02f, _moundPos.Z));
	}

	/// <summary>Leave the pushed pile where it is, as real snow in the field.</summary>
	void DropPush()
	{
		if (Push <= 1e-4f) { Push = 0f; _pushShown = 0f; _mound.Visible = false; return; }
		Vector3 r = MoundRadii(Push);
		Field.Deposit(_moundPos, Push, Mathf.Max(0.18f, (r.X + r.Z) * 0.45f));
		Push = 0f;
		_pushShown = 0f;
		_mound.Visible = false;
	}

	/// <summary>Ignore toss presses for a moment (e.g. the button that just un-paused).</summary>
	public void Hold(float seconds) => _cooldown = Mathf.Max(_cooldown, seconds);

	static void Rumble(float weak, float strong, float seconds)
	{
		if (!GameState.UsingController) return;
		Input.StartJoyVibration(GameState.ControllerDevice, Mathf.Clamp(weak, 0f, 1f), Mathf.Clamp(strong, 0f, 1f), seconds);
	}

	public void DebugToss(float volume)
	{
		Load = volume;
		Toss();
	}

	void Toss()
	{
		_tossT = 0f;
		_cooldown = 0.55f;
		float vol = Load;
		Load = 0f;
		Audio?.PlayWhoosh(vol > 0.001f ? 1f : 0.5f);
		Rumble(0.25f, vol > 0.001f ? 0.35f + 0.4f * Mathf.Clamp(vol / Capacity, 0f, 1f) : 0.1f, 0.14f);
		if (vol <= 0.001f) return;

		Vector3 fwd = Player.FlatForward;
		Vector3 right = Player.FlatRight;
		float ang = Mathf.Clamp(Mathf.DegToRad(36f) + Player.Pitch * 0.6f, Mathf.DegToRad(12f), Mathf.DegToRad(70f));
		Vector3 start = _blade.GlobalPosition + fwd * 0.2f + Vector3.Up * 0.25f;
		int pieces = vol > 0.02f ? 5 : 3;
		var parent = GetTree().CurrentScene;
		for (int n = 0; n < pieces; n++)
		{
			float speed = 6.2f + _rng.RandfRange(-0.6f, 0.6f);
			float a = ang + _rng.RandfRange(-0.08f, 0.08f);
			Vector3 vel = (fwd * Mathf.Cos(a) + Vector3.Up * Mathf.Sin(a)) * speed + right * _rng.RandfRange(-0.45f, 0.45f);
			var clump = new SnowClump
			{
				Field = Field,
				Audio = Audio,
				Volume = vol / pieces,
				Velocity = vel,
				Delay = n * 0.025f,
			};
			parent.AddChild(clump);
			clump.GlobalPosition = start + right * _rng.RandfRange(-0.12f, 0.12f);
		}
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		_tossT = Mathf.Min(1f, _tossT + dt / 0.5f);
		_sway = _sway.Lerp(Vector2.Zero, 1f - Mathf.Exp(-8f * dt));
		_jiggleT += dt;
		Apply(dt);

		_loadMesh.Visible = Load > 0.0005f;
		float f = LoadFraction;
		_loadMesh.Scale = new Vector3(0.7f + 0.15f * f, 0.2f + 0.9f * f, 0.55f + 0.15f * f);
	}

	void Apply(float dt)
	{
		float b = Mathf.SmoothStep(0f, 1f, _scrapeBlend);
		Vector3 pos = IdlePos.Lerp(ScrapePos, b);
		Vector3 rot = IdleRot.Lerp(ScrapeRot, b);

		// Toss: a quick upward flick that eases back down.
		float t = _tossT;
		float flick = t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.25f) / 0.75f);
		pos += new Vector3(-0.05f, 0.16f, -0.12f) * flick;
		rot += new Vector3(Mathf.DegToRad(48f), Mathf.DegToRad(-6f), Mathf.DegToRad(8f)) * flick;

		// Weight, sway and walking bob.
		pos.Y -= 0.04f * LoadFraction;
		pos += new Vector3(-_sway.X, _sway.Y, 0f);
		rot += new Vector3(_sway.Y * 0.6f, -_sway.X * 0.8f, 0f);
		if (Player != null)
		{
			pos.Y += Mathf.Sin(Player.BobPhase * 2f) * 0.008f * Player.BobAmount;
			pos.X += Mathf.Cos(Player.BobPhase) * 0.008f * Player.BobAmount;
		}

		// A little rumble while the blade bites into snow.
		float j = _intensity * 0.004f;
		pos += new Vector3(Mathf.Sin(_jiggleT * 71f) * j, Mathf.Sin(_jiggleT * 53f + 1f) * j, 0f);

		_pivot.Position = pos;
		_pivot.Rotation = rot;
	}
}
