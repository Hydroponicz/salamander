using Godot;

namespace SnowDay;

/// <summary>
/// The first-person shovel. It is a life-size model held in front of the camera, and the snow
/// only reacts where that model actually is: every physics tick the underside of the scoop is
/// tested against the snow, and only snow above the blade is cut away. The snow is only touched
/// while the button is held, which also lowers the shovel into a working pose (your arms reach down a little to set it on the ground); look
/// up, let go or toss, and the blade lifts clear.
/// </summary>
public partial class Shovel : Node3D
{
	public Player Player;
	public SnowField Field;
	public Ambience Audio;

	public const float Capacity = 0.045f;   // m³ the scoop holds before it starts pushing a berm
	public const float MaxPush = 0.22f;      // m³ of pushed snow before it spills off the sides
	const float SpillPerMetre = 0.22f;       // fraction of the pushed pile shed per metre walked

	const float ShaftLength = 1.15f;
	const float ArmReach = 0.15f;            // how far your arms can lower the blade to meet the ground
	const float EdgeBite = 0.02f;            // the metal edge scrapes slightly below the blade's underside

	// Scoop geometry in blade space (underside of the plate).
	const float ScoopHalfWidth = 0.25f;
	const float ScoopBottomY = -0.032f;
	const float ScoopBackZ = 0.02f;
	const float ScoopFrontZ = -0.405f;
	const float ScoopMidZ = (ScoopBackZ + ScoopFrontZ) / 2f;

	public float Load { get; private set; }
	/// <summary>Snow being pushed ahead of the blade once it is full.</summary>
	public float Push { get; private set; }
	public float PushFraction => Mathf.Clamp(Push / MaxPush, 0f, 1f);
	public float LoadFraction => Mathf.Clamp(Load / Capacity, 0f, 1f);
	public bool Scraping { get; private set; }
	public bool ForceScrape;   // used by the debug/screenshot tools

	// Poses relative to the camera. Idle carries the blade well clear of the ground; the working
	// pose holds it low and out in front, where it meets the ground when you look down at it.
	static readonly Vector3 IdlePos = new(0.30f, -0.25f, -0.28f);
	static readonly Vector3 IdleRot = new(Mathf.DegToRad(-6f), Mathf.DegToRad(7f), Mathf.DegToRad(-5f));
	static readonly Vector3 ScrapePos = new(0.20f, -0.42f, -0.30f);
	static readonly Vector3 ScrapeRot = new(Mathf.DegToRad(-14f), Mathf.DegToRad(3f), Mathf.DegToRad(-2f));

	// Two copies of the shovel's frame: _body is where the shovel really is (steady, used for all
	// collision with snow and objects), _pivot is what you see, which adds sway, walking bob and a
	// little rumble on top. Keeping those cosmetic wobbles out of the physics stops the blade from
	// re-cutting and disturbing the snow it is already resting in.
	Node3D _body, _bodyBlade;
	Node3D _pivot;
	Node3D _blade;
	MeshInstance3D _loadMesh;
	float _scrapeBlend;
	float _tossT = 1f;
	float _cooldown;
	float _intensity;
	Vector2 _sway;
	float _jiggleT;
	float _rumbleTimer;

	// The blade is kept out of solid objects: if the scoop overlaps one, the shovel slides back
	// toward you until it's clear, and creeps forward again once there's room.
	const float MaxRetract = 0.9f;
	const float RetractStep = 0.035f;
	static readonly BoxShape3D ScoopShape = new() { Size = new Vector3(0.52f, 0.12f, 0.44f) };
	static readonly Transform3D ScoopLocal = new(Basis.Identity, new Vector3(0, 0.03f, -0.19f));
	float _retract;
	PhysicsShapeQueryParameters3D _query;

	/// <summary>True while the blade is touching snow or resting on the ground.</summary>
	public bool InContact { get; private set; }

	/// <summary>Running totals (m³) of where cut snow went: handy for tuning and debugging.</summary>
	public float StatScooped, StatShoved, StatPressed;

	// Pushed pile: written into the snow field as a berm ahead of the blade (see SnowField.StampBerm).
	Vector3 _lastFront;
	bool _lastFrontValid;
	Vector3 _stampOrigin, _stampForward;
	SnowField.BladeFrame? _lastFrame;   // where the scoop was last tick, to tell how snow got in
	float _shoveVolume, _shoveTimer;
	Vector2 _shoveDir;
	Vector3 _shoveMid, _shoveForward, _shoveRight;
	readonly RandomNumberGenerator _rng = new();

	public override void _Ready()
	{
		_rng.Randomize();
		_pivot = new Node3D();
		AddChild(_pivot);
		_body = new Node3D();
		AddChild(_body);
		_bodyBlade = new Node3D { Position = new Vector3(0, 0, -ShaftLength), Rotation = new Vector3(Mathf.DegToRad(26f), 0, 0) };
		_body.AddChild(_bodyBlade);

		var wood = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.42f, 0.24f), Roughness = 0.65f };
		var grip = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.5f };
		var plastic = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.2f, 0.17f), Roughness = 0.42f };
		var metal = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.74f, 0.78f), Metallic = 0.85f, Roughness = 0.3f };
		var snow = new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.97f, 1f), Roughness = 0.9f };

		// Shaft runs from the grip at the pivot down along -Z.
		Part(_pivot, new CylinderMesh { TopRadius = 0.017f, BottomRadius = 0.017f, Height = ShaftLength, RadialSegments = 12 },
			wood, new Vector3(0, 0, -ShaftLength / 2f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.13f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.02f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.11f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.09f), new Vector3(0, 0, Mathf.Pi / 2f));

		_blade = new Node3D { Position = new Vector3(0, 0, -ShaftLength), Rotation = new Vector3(Mathf.DegToRad(26f), 0, 0) };
		_pivot.AddChild(_blade);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.022f, 0.4f) }, plastic, new Vector3(0, -0.02f, -0.18f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.15f, 0.022f) }, plastic, new Vector3(0, 0.05f, 0.01f), new Vector3(Mathf.DegToRad(-12f), 0, 0));
		Part(_blade, new BoxMesh { Size = new Vector3(0.022f, 0.08f, 0.38f) }, plastic, new Vector3(-0.25f, 0.015f, -0.17f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.022f, 0.08f, 0.38f) }, plastic, new Vector3(0.25f, 0.015f, -0.17f), Vector3.Zero);
		Part(_blade, new BoxMesh { Size = new Vector3(0.5f, 0.012f, 0.035f) }, metal, new Vector3(0, -0.026f, -0.39f), Vector3.Zero);
		Part(_blade, new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.03f, Height = 0.12f, RadialSegments = 12 },
			plastic, new Vector3(0, 0.02f, 0.05f), new Vector3(Mathf.Pi / 2f, 0, 0));

		// A low heap of snow sitting in the scoop.
		_loadMesh = Part(_blade, new SphereMesh { Radius = 0.25f, Height = 0.25f, IsHemisphere = true, RadialSegments = 20, Rings = 6 },
			SnowField.SnowMaterial, new Vector3(0, -0.012f, -0.19f), Vector3.Zero);
		_loadMesh.Visible = false;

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
		_scrapeBlend = Mathf.MoveToward(_scrapeBlend, want ? 1f : 0f, dt * 9f);

		PlaceBody();
		KeepBladeOutOfObjects();
		PlaceBody();
		float target = CollideWithSnow(dt);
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
	/// Test the scoop's underside against the snow and cut away whatever it passes through.
	/// Returns how loud/strong the scrape should feel (0..1).
	/// </summary>
	float CollideWithSnow(float dt)
	{
		// Mid-toss the blade is up in the air and flipping: it touches nothing.
		var blade = _bodyBlade.GlobalTransform;
		Vector3 up = blade.Basis.Y.Normalized();
		if (_tossT < 1f || up.Y < 0.3f)
		{
			_lastFrame = null;
			LiftOff();
			return 0f;
		}

		Vector3 across = blade.Basis.X.Normalized();
		Vector3 back = blade.Basis.Z.Normalized();
		Vector3 mid = blade * new Vector3(0, ScoopBottomY, ScoopMidZ);

		// The shovel only works the snow while the button is held. Otherwise it passes over or
		// through snow without disturbing it (we still remember where it was, so the first tick
		// of a stroke knows which way the blade is moving).
		if (!Scraping)
		{
			_lastFrame = new SnowField.BladeFrame { Center = mid, Up = up, Across = across, Back = back };
			LiftOff();
			return 0f;
		}
		Vector3 front = blade * new Vector3(0, ScoopBottomY, ScoopFrontZ);
		Vector3 forward = new Vector3(-back.X, 0, -back.Z).Normalized();
		Vector3 right = new Vector3(-forward.Z, 0, forward.X);
		float lowest = LowestScoopPoint(blade, out Vector3 lowPoint);
		float ground = Field.GroundHeight(lowPoint);

		// Lift last tick's berm out, cut, then decide whether we're still pushing.
		Field.Unstamp();
		var frame = new SnowField.BladeFrame { Center = mid, Up = up, Across = across, Back = back };
		float moved = Field.CutUnderBlade(mid, up, across, back, ScoopHalfWidth,
			ScoopFrontZ - ScoopMidZ, ScoopBackZ - ScoopMidZ, EdgeBite, _lastFrame, out float scooped, out float pressed);
		Vector3 motion = _lastFrame is SnowField.BladeFrame last ? mid - last.Center : Vector3.Zero;
		_lastFrame = frame;
		InContact = moved > 0f || lowest <= ground + 0.03f;

		// Only snow that came in over the front edge ends up in the scoop. Snow the blade was
		// set down onto packs flat under it; snow bumped with a side or the back is shoved along.
		float shoved = Mathf.Max(0f, moved - scooped - pressed);
		StatScooped += scooped;
		StatShoved += shoved;
		StatPressed += pressed;
		ShoveAside(shoved, mid, forward, right, motion, dt);

		if (!InContact)
		{
			LiftOff();
			return 0f;
		}

		// Fill the scoop first; anything more gets pushed along in front of it.
		float onBlade = Mathf.Min(scooped, Mathf.Max(0f, Capacity - Load));
		Load += onBlade;
		Push += scooped - onBlade;

		float travel = _lastFrontValid ? new Vector2(front.X - _lastFront.X, front.Z - _lastFront.Z).Length() : 0f;
		_lastFront = front;
		_lastFrontValid = true;

		// A pushed pile sheds snow off both ends of the blade as you walk, leaving soft ridges.
		if (Push > 0.002f)
		{
			float spill = Push * Mathf.Min(1f, SpillPerMetre * travel) + Mathf.Max(0f, Push - MaxPush);
			if (spill > 1e-5f)
			{
				Push -= spill;
				float side = ScoopHalfWidth + 0.28f;
				Vector3 at = new Vector3(front.X, 0, front.Z) - forward * 0.12f;
				Field.Deposit(at + right * side, spill * 0.5f, 0.13f);
				Field.Deposit(at - right * side, spill * 0.5f, 0.13f);
			}
		}

		_stampOrigin = new Vector3(front.X, 0, front.Z);
		_stampForward = forward;
		Field.StampBerm(_stampOrigin, _stampForward, ScoopHalfWidth + 0.01f, 0.03f, Push);

		float speed = new Vector2(Player.Velocity.X, Player.Velocity.Z).Length();
		return Mathf.Clamp(moved / dt / 0.025f, 0f, 1f) * 0.75f
			+ Mathf.Clamp(speed / 2.5f, 0f, 1f) * (0.2f + 0.3f * PushFraction);
	}

	bool ScoopOverlaps(Transform3D blade)
	{
		_query ??= new PhysicsShapeQueryParameters3D
		{
			Shape = ScoopShape,
			CollisionMask = Layers.Props,
			CollideWithAreas = false,
		};
		_query.Transform = blade * ScoopLocal;
		return GetWorld3D().DirectSpaceState.IntersectShape(_query, 1).Count > 0;
	}

	void KeepBladeOutOfObjects()
	{
		var blade = _bodyBlade.GlobalTransform;
		if (ScoopOverlaps(blade))
		{
			_retract = Mathf.Min(MaxRetract, _retract + RetractStep);
			return;
		}
		if (_retract <= 0f) return;
		// Would the blade still be clear a little further out?
		Vector3 outward = Player.Camera.GlobalBasis * new Vector3(0, -0.3f, -1f) * Mathf.Min(RetractStep, _retract);
		if (!ScoopOverlaps(new Transform3D(blade.Basis, blade.Origin + outward)))
			_retract = Mathf.Max(0f, _retract - RetractStep);
	}

	/// <summary>
	/// Put snow the blade displaced (rather than scooped) back down just outside the scoop:
	/// beside it when pressed straight down, or on the side it was moving toward.
	/// </summary>
	void ShoveAside(float volume, Vector3 mid, Vector3 forward, Vector3 right, Vector3 motion, float dt)
	{
		// Collected over a few ticks and laid down as one soft mound, so a sideways sweep leaves
		// a smooth ridge instead of a scatter of tiny lumps.
		Vector2 m = new(motion.X, motion.Z);
		if (volume > 0f)
		{
			_shoveVolume += volume;
			_shoveDir += m.Normalized() * volume;
			_shoveMid = new Vector3(mid.X, 0, mid.Z);
			_shoveForward = forward;
			_shoveRight = right;
		}
		_shoveTimer += dt;
		if (_shoveVolume <= 0f || (_shoveVolume < 0.003f && _shoveTimer < 0.15f)) return;
		FlushShove();
	}

	void FlushShove()
	{
		_shoveTimer = 0f;
		if (_shoveVolume <= 1e-6f) { _shoveVolume = 0f; return; }
		float halfLength = (ScoopBackZ - ScoopFrontZ) * 0.5f;
		Vector2 m = _shoveDir;
		Vector3 dir = m.Length() > 1e-6f ? new Vector3(m.X, 0, m.Y).Normalized() : _shoveRight;
		float along = Mathf.Abs(dir.Dot(_shoveRight)) * (ScoopHalfWidth + 0.14f)
			+ Mathf.Abs(dir.Dot(_shoveForward)) * (halfLength + 0.14f);
		Field.Deposit(_shoveMid + dir * along, _shoveVolume, 0.16f);
		_shoveVolume = 0f;
		_shoveDir = Vector2.Zero;
	}

	/// <summary>The blade has left the snow: whatever it was pushing stays where it is.</summary>
	void LiftOff()
	{
		FlushShove();
		InContact = false;
		_lastFrontValid = false;
		if (Push > 0f)
		{
			// The berm was lifted out for this tick's test; put it back and let it settle.
			Field.StampBerm(_stampOrigin, _stampForward, ScoopHalfWidth + 0.01f, 0.03f, Push);
			DropPush();
		}
	}

	/// <summary>World height of the lowest corner of the scoop's underside.</summary>
	static float LowestScoopPoint(Transform3D blade, out Vector3 point)
	{
		float low = float.MaxValue;
		point = blade.Origin;
		foreach (float x in new[] { -ScoopHalfWidth, ScoopHalfWidth })
		foreach (float z in new[] { ScoopBackZ, ScoopFrontZ })
		{
			Vector3 p = blade * new Vector3(x, ScoopBottomY, z);
			if (p.Y < low) { low = p.Y; point = p; }
		}
		return low;
	}

	/// <summary>Leave the pushed pile where it is, as ordinary snow that settles.</summary>
	void DropPush()
	{
		Field.CommitStamp();
		Push = 0f;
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
		Vector3 start = _bodyBlade.GlobalPosition + fwd * 0.2f + Vector3.Up * 0.25f;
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
		_loadMesh.Scale = new Vector3(0.8f + 0.15f * f, 0.12f + 0.38f * f, 0.62f + 0.14f * f);
	}

	/// <summary>Where the shovel really is: the working pose with no cosmetic wobble.</summary>
	void PlaceBody()
	{
		float b = Mathf.SmoothStep(0f, 1f, _scrapeBlend);
		Vector3 pos = IdlePos.Lerp(ScrapePos, b);
		Vector3 rot = IdleRot.Lerp(ScrapeRot, b);

		// Toss: a quick upward flick that eases back down.
		float flick = Flick;
		pos += new Vector3(-0.05f, 0.16f, -0.12f) * flick;
		rot += new Vector3(Mathf.DegToRad(48f), Mathf.DegToRad(-6f), Mathf.DegToRad(8f)) * flick;

		// A full scoop sags a little; pulled back toward you if the blade would go into something.
		pos.Y -= 0.04f * LoadFraction;
		pos += new Vector3(0, 0.3f, 1f) * _retract;

		_body.Position = pos;
		_body.Rotation = rot;
		if (Player?.Camera == null || Field == null) return;

		// Your hands keep a working blade steady on the ground while your head bobs as you walk.
		Basis toLocal = Player.Camera.GlobalBasis.Inverse();
		_body.Position -= toLocal * (Player.GlobalBasis * Player.HeadBob) * b;

		// Your arms lower the working blade to meet the ground (within reach), and the blade can
		// never sink into the ground. Snow is soft, so the blade goes through that instead.
		float lowest = LowestScoopPoint(_bodyBlade.GlobalTransform, out Vector3 lowPoint);
		float gap = lowest - (Field.GroundHeight(lowPoint) + 0.004f);
		float down = gap < 0f ? gap : Mathf.Min(gap, ArmReach * b * (1f - flick));
		if (Mathf.Abs(down) > 1e-5f)
			_body.Position += toLocal * (Vector3.Down * down);
	}

	float Flick
	{
		get
		{
			float t = _tossT;
			return t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : 1f - Mathf.SmoothStep(0f, 1f, (t - 0.25f) / 0.75f);
		}
	}

	/// <summary>What you see: the real shovel plus sway, a little walking bob and scrape rumble.</summary>
	void Apply(float dt)
	{
		PlaceBody();
		float b = Mathf.SmoothStep(0f, 1f, _scrapeBlend);
		float loose = 1f - 0.7f * b;   // a working blade is braced against the ground and moves less
		Vector3 pos = _body.Position;
		Vector3 rot = _body.Rotation;
		pos += new Vector3(-_sway.X, _sway.Y, 0f) * loose;
		rot += new Vector3(_sway.Y * 0.6f, -_sway.X * 0.8f, 0f) * loose;
		if (Player != null)
		{
			pos.Y += Mathf.Sin(Player.BobPhase * 2f) * 0.008f * Player.BobAmount * loose;
			pos.X += Mathf.Cos(Player.BobPhase) * 0.008f * Player.BobAmount * loose;
		}
		float j = _intensity * 0.0025f;
		pos += new Vector3(Mathf.Sin(_jiggleT * 71f) * j, Mathf.Sin(_jiggleT * 53f + 1f) * j, 0f);
		_pivot.Position = pos;
		_pivot.Rotation = rot;

		// The wobble must never show the blade poking into the ground.
		if (Player?.Camera == null || Field == null) return;
		float lowest = LowestScoopPoint(_blade.GlobalTransform, out Vector3 lowPoint);
		float gap = lowest - (Field.GroundHeight(lowPoint) + 0.002f);
		if (gap < 0f)
			_pivot.Position += Player.Camera.GlobalBasis.Inverse() * (Vector3.Up * -gap);
	}
}
