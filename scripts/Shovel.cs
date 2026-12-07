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

	/// <summary>The shovel in your hands (see <see cref="Gear"/>); change it with <see cref="Equip"/>.</summary>
	public ShovelSpec Spec { get; private set; } = Gear.Shovel(Gear.Starter);
	public float Capacity => Spec.Capacity;  // m³ the scoop holds before it starts pushing a berm
	public float MaxPush => Spec.MaxPush;    // m³ of pushed snow before it spills off the sides
	float SpillPerMetre => 0.22f * Gear.WaxGlide;   // fraction of the pushed pile shed per metre walked

	const float ShaftLength = 1.15f;
	const float ArmReach = 0.8f;             // how far your arms can lower the blade to meet the ground
	static readonly float BladeAngle = Mathf.DegToRad(26f);   // blade plate relative to the shaft
	static readonly float WorkingTilt = Mathf.DegToRad(-9f);  // front edge down, like pushing a real shovel
	float EdgeBite => Spec.EdgeBite;         // the edge scrapes slightly below the blade's underside

	// Scoop geometry in blade space (underside of the plate).
	float ScoopHalfWidth => Spec.HalfWidth;
	const float ScoopBottomY = -0.032f;
	const float ScoopBackZ = 0.02f;
	float ScoopFrontZ => -(Spec.Length + 0.005f);
	float ScoopMidZ => (ScoopBackZ + ScoopFrontZ) / 2f;

	public float Load { get; private set; }
	/// <summary>Snow being pushed ahead of the blade once it is full.</summary>
	public float Push { get; private set; }
	public float PushFraction => Mathf.Clamp(Push / MaxPush, 0f, 1f);
	public float LoadFraction => Mathf.Clamp(Load / Capacity, 0f, 1f);
	public bool Scraping { get; private set; }
	public bool ForceScrape;
	/// <summary>True while the throw is being wound up (left/right then aims instead of walking).</summary>
	public bool WindingUp => _charging;   // used by the debug/screenshot tools

	// Poses relative to the camera. Idle carries the blade well clear of the ground; the working
	// pose holds it low and out in front, where it meets the ground when you look down at it.
	static readonly Vector3 IdlePos = new(0.30f, -0.25f, -0.28f);
	static readonly Vector3 IdleRot = new(Mathf.DegToRad(-6f), Mathf.DegToRad(7f), Mathf.DegToRad(-5f));
	static readonly Vector3 ScrapePos = new(0.20f, -0.42f, -0.30f);
	static readonly Vector3 ScrapeRot = new(Mathf.DegToRad(-14f), Mathf.DegToRad(3f), Mathf.DegToRad(-0.5f));

	// Two copies of the shovel's frame: _body is where the shovel really is (steady, used for all
	// collision with snow and objects), _pivot is what you see, which adds sway, walking bob and a
	// little rumble on top. Keeping those cosmetic wobbles out of the physics stops the blade from
	// re-cutting and disturbing the snow it is already resting in.
	Node3D _body, _bodyBlade;
	Node3D _pivot;
	Node3D _blade;
	MeshInstance3D _loadMesh;
	Node3D _bladeParts;
	StandardMaterial3D _shaftMat;
	float _scrapeBlend;
	float _tossT = 1f;

	// Throwing: hold the toss button to wind up (longer = farther), steer to either side with
	// the strafe keys / left stick, and let go to throw. While winding up with snow in the scoop,
	// a faint dotted arc shows where it will land.
	float ChargeTime => Spec.ChargeTime * Gear.ChargeBonus;   // seconds to a full wind-up
	const float TapSpeed = 3.6f, FullSpeed = 8.6f;
	const float SideAngle = 62f;             // degrees off straight ahead for a side throw
	bool _charging;
	float _charge, _wind, _side, _tossSide, _tossPower, _chargeRumble;
	public float ForceCharge = -1f, ForceSide;   // used by the debug/screenshot tools
	MeshInstance3D[] _arcDots;
	MeshInstance3D _landRing;
	StandardMaterial3D _arcMat;
	readonly System.Collections.Generic.List<Vector3> _arcPath = new();
	float _arcPhase;
	float _cooldown;
	float _intensity;
	Vector2 _sway;
	float _jiggleT;
	float _rumbleTimer;

	// The blade is kept out of solid objects: if the scoop overlaps one, the shovel slides back
	// toward you until it's clear, and creeps forward again once there's room.
	const float MaxRetract = 0.9f;
	const float RetractStep = 0.035f;
	readonly BoxShape3D _scoopShape = new();
	Transform3D _scoopLocal;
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
	float _squeezed;   // snow waiting to be squeezed out around the blade's ends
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
		_bodyBlade = new Node3D { Position = new Vector3(0, 0, -ShaftLength), Rotation = new Vector3(BladeAngle, 0, 0) };
		_body.AddChild(_bodyBlade);

		_shaftMat = new StandardMaterial3D { AlbedoColor = Spec.Shaft, Roughness = 0.65f };
		var wood = _shaftMat;
		var grip = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.12f, 0.13f), Roughness = 0.5f };

		// Shaft runs from the grip at the pivot down along -Z.
		Part(_pivot, new CylinderMesh { TopRadius = 0.017f, BottomRadius = 0.017f, Height = ShaftLength, RadialSegments = 12 },
			wood, new Vector3(0, 0, -ShaftLength / 2f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.13f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.02f), new Vector3(Mathf.Pi / 2f, 0, 0));
		Part(_pivot, new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.11f, RadialSegments = 12 },
			grip, new Vector3(0, 0, 0.09f), new Vector3(0, 0, Mathf.Pi / 2f));

		_blade = new Node3D { Position = new Vector3(0, 0, -ShaftLength), Rotation = new Vector3(Mathf.DegToRad(26f), 0, 0) };
		_pivot.AddChild(_blade);
		BuildBlade();

		// Aiming preview: soft dots drifting along the arc and a ring where the snow will land.
		_arcMat = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = new Color(0.93f, 0.97f, 1f, 0f),
			NoDepthTest = false,
		};
		var dotMesh = new SphereMesh { Radius = 0.03f, Height = 0.06f, RadialSegments = 8, Rings = 4 };
		_arcDots = new MeshInstance3D[16];
		for (int n = 0; n < _arcDots.Length; n++)
		{
			_arcDots[n] = new MeshInstance3D
			{
				Mesh = dotMesh, MaterialOverride = _arcMat, TopLevel = true, Visible = false,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_arcDots[n]);
		}
		_landRing = new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = 0.22f, OuterRadius = 0.3f, Rings = 32, RingSegments = 6 },
			MaterialOverride = _arcMat, TopLevel = true, Visible = false,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		AddChild(_landRing);

		Apply(0f);
	}

	/// <summary>Swap to a different shovel from the garage.</summary>
	public void Equip(ShovelSpec spec)
	{
		if (spec == Spec) return;
		LiftOff();
		Spec = spec;
		Load = Mathf.Min(Load, Capacity);
		_lastFrame = null;
		if (_blade != null) BuildBlade();
	}

	/// <summary>Build the blade's model (and its collision box) for the current shovel.</summary>
	void BuildBlade()
	{
		_bladeParts?.QueueFree();
		_bladeParts = new Node3D();
		_blade.AddChild(_bladeParts);
		_shaftMat.AlbedoColor = Spec.Shaft;

		var body = Spec.SteelBlade
			? new StandardMaterial3D { AlbedoColor = Spec.Blade, Metallic = 0.7f, Roughness = 0.35f }
			: new StandardMaterial3D { AlbedoColor = Spec.Blade, Roughness = 0.42f };
		var metal = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.74f, 0.78f), Metallic = 0.85f, Roughness = 0.3f };
		var socket = Spec.SteelBlade ? new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.22f), Roughness = 0.5f } : body;

		float w = Spec.HalfWidth * 2f, l = Spec.Length, wall = Spec.WallHeight;
		float side = wall * 0.53f;
		Part(_bladeParts, new BoxMesh { Size = new Vector3(w, 0.022f, l) }, body, new Vector3(0, -0.02f, -(l / 2f - 0.02f)), Vector3.Zero);
		Part(_bladeParts, new BoxMesh { Size = new Vector3(w, wall, 0.022f) }, body, new Vector3(0, wall / 3f, 0.01f), new Vector3(Mathf.DegToRad(-12f), 0, 0));
		Part(_bladeParts, new BoxMesh { Size = new Vector3(0.022f, side, l - 0.02f) }, body, new Vector3(-Spec.HalfWidth, side * 0.19f, -(l / 2f - 0.03f)), Vector3.Zero);
		Part(_bladeParts, new BoxMesh { Size = new Vector3(0.022f, side, l - 0.02f) }, body, new Vector3(Spec.HalfWidth, side * 0.19f, -(l / 2f - 0.03f)), Vector3.Zero);
		Part(_bladeParts, new BoxMesh { Size = new Vector3(w, 0.012f, 0.035f) }, metal, new Vector3(0, -0.026f, -(l - 0.01f)), Vector3.Zero);
		Part(_bladeParts, new CylinderMesh { TopRadius = 0.026f, BottomRadius = 0.03f, Height = 0.12f, RadialSegments = 12 },
			socket, new Vector3(0, 0.02f, 0.05f), new Vector3(Mathf.Pi / 2f, 0, 0));

		// A low heap of snow sitting in the scoop.
		_loadMesh = Part(_bladeParts, new SphereMesh { Radius = 0.25f, Height = 0.25f, IsHemisphere = true, RadialSegments = 20, Rings = 6 },
			SnowField.SnowMaterial, new Vector3(0, -0.012f, -(l / 2f - 0.01f)), Vector3.Zero);
		_loadMesh.Visible = false;

		_scoopShape.Size = new Vector3(w + 0.02f, 0.12f, l + 0.04f);
		_scoopLocal = new Transform3D(Basis.Identity, new Vector3(0, 0.03f, -(l / 2f - 0.01f)));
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

		UpdateThrow(dt);
		bool want = (ForceScrape || (Player.InputEnabled && Input.IsActionPressed("scrape"))) && _tossT >= 1f && !_charging;
		Scraping = want;
		_scrapeBlend = Mathf.MoveToward(_scrapeBlend, want ? 1f : 0f, dt * 9f);

		PlaceBody();
		KeepBladeOutOfObjects();
		PlaceBody();
		float target = CollideWithSnow(dt);
		_intensity = Mathf.Lerp(_intensity, target, 1f - Mathf.Exp(-14f * dt));
		Audio?.SetScrape(_intensity);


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
		float squeezed = Field.StampBerm(_stampOrigin, _stampForward, ScoopHalfWidth + 0.01f, 0.03f, Push);
		if (squeezed > 1e-6f)
		{
			// Pushed up against a wall or post: the pile can't go forward, so it packs up as high as
			// snow will stand and the rest squeezes out around the ends of the blade.
			Push -= squeezed;
			_squeezed += squeezed;
		}
		if (_squeezed > 0.002f || (_squeezed > 0f && Push <= 0f))
		{
			float side = ScoopHalfWidth + 0.22f;
			Vector3 at = new Vector3(front.X, 0, front.Z) - forward * 0.08f;
			Field.Deposit(at + right * side, _squeezed * 0.5f, 0.16f);
			Field.Deposit(at - right * side, _squeezed * 0.5f, 0.16f);
			_squeezed = 0f;
		}

		float speed = new Vector2(Player.Velocity.X, Player.Velocity.Z).Length();
		return Mathf.Clamp(moved / dt / 0.025f, 0f, 1f) * 0.75f
			+ Mathf.Clamp(speed / 2.5f, 0f, 1f) * (0.2f + 0.3f * PushFraction);
	}

	bool ScoopOverlaps(Transform3D blade)
	{
		_query ??= new PhysicsShapeQueryParameters3D
		{
			Shape = _scoopShape,
			CollisionMask = Layers.Props,
			CollideWithAreas = false,
		};
		_query.Transform = blade * _scoopLocal;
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
			_squeezed += Field.StampBerm(_stampOrigin, _stampForward, ScoopHalfWidth + 0.01f, 0.03f, Push);
			DropPush();
		}
		if (_squeezed > 0f)
		{
			var right = new Vector3(-_stampForward.Z, 0, _stampForward.X);
			Vector3 at = _stampOrigin - _stampForward * 0.08f;
			Field.Deposit(at + right * (ScoopHalfWidth + 0.22f), _squeezed * 0.5f, 0.16f);
			Field.Deposit(at - right * (ScoopHalfWidth + 0.22f), _squeezed * 0.5f, 0.16f);
			_squeezed = 0f;
		}
	}

	/// <summary>World height of the lowest corner of the scoop's underside.</summary>
	float LowestScoopPoint(Transform3D blade, out Vector3 point)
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

	public void DebugLoad(float volume) => Load = volume;

	public void DebugToss(float volume)
	{
		Load = volume;
		Toss(0.45f, 0f);
	}

	/// <summary>Wind-up while the toss button is held; the throw happens on release.</summary>
	void UpdateThrow(float dt)
	{
		if (ForceCharge >= 0f)
		{
			_charging = true;
			_charge = ForceCharge;
			_side = ForceSide;
			return;
		}
		if (!_charging)
		{
			if (Player.InputEnabled && _tossT >= 1f && _cooldown <= 0f && Input.IsActionJustPressed("toss"))
			{
				_charging = true;
				_charge = 0f;
				_side = 0f;
			}
			return;
		}
		if (!Player.InputEnabled)
		{
			_charging = false;   // paused mid wind-up: just lower the shovel again
			return;
		}

		_charge = Mathf.Min(1f, _charge + dt / ChargeTime);
		float aim = Input.GetAxis("move_left", "move_right");
		float target = Mathf.Abs(aim) > 0.35f ? Mathf.Sign(aim) : 0f;
		_side = Mathf.MoveToward(_side, target, dt * 5f);

		// A soft hum on a gamepad that swells as you wind up.
		_chargeRumble -= dt;
		if (_chargeRumble <= 0f)
		{
			_chargeRumble = 0.09f;
			Rumble(0.04f + 0.22f * _charge * _charge, 0f, 0.12f);
		}

		if (!Input.IsActionPressed("toss"))
		{
			_charging = false;
			Toss(_charge, _side);
		}
	}

	/// <summary>Throw speed for a wind-up amount: a tap flicks snow just aside, a full wind-up flings it.</summary>
	float ThrowSpeed(float charge) =>
		Mathf.Lerp(TapSpeed, FullSpeed, Mathf.SmoothStep(0f, 1f, charge)) * Spec.Throw * Gear.ThrowBonus;

	/// <summary>Starting point and velocity of the snow for a throw (the middle of the spread).</summary>
	void ThrowStart(float charge, float side, out Vector3 start, out Vector3 vel)
	{
		Vector3 fwd = Player.FlatForward;
		Vector3 right = Player.FlatRight;
		float yaw = Mathf.DegToRad(SideAngle) * side;
		Vector3 dir = (fwd * Mathf.Cos(yaw) + right * Mathf.Sin(yaw)).Normalized();
		float ang = Mathf.Clamp(Mathf.DegToRad(36f) + Player.Pitch * 0.6f, Mathf.DegToRad(12f), Mathf.DegToRad(70f));
		start = ReleasePoint() + dir * 0.2f + Vector3.Up * 0.25f;
		vel = (dir * Mathf.Cos(ang) + Vector3.Up * Mathf.Sin(ang)) * ThrowSpeed(charge);
	}

	/// <summary>Where the blade is at the moment of release: the shovel's carrying pose.</summary>
	Vector3 ReleasePoint()
	{
		var carry = new Transform3D(Basis.FromEuler(IdleRot), IdlePos);
		return (GlobalTransform * carry * _bodyBlade.Transform).Origin;
	}

	void Toss(float charge, float side)
	{
		_tossT = 0f;
		_tossSide = side;
		_tossPower = charge;
		_cooldown = 0.3f;
		float vol = Load;
		Load = 0f;
		Audio?.PlayWhoosh(vol > 0.001f ? 0.55f + 0.45f * charge : 0.35f + 0.25f * charge);
		Rumble(0.15f + 0.2f * charge, vol > 0.001f ? (0.2f + 0.4f * charge) * (0.5f + 0.5f * Mathf.Clamp(vol / Capacity, 0f, 1f)) : 0.08f, 0.14f);
		if (vol <= 0.001f) return;

		ThrowStart(charge, side, out Vector3 start, out Vector3 baseVel);
		Vector3 right = Player.FlatRight;
		Vector3 across = new Vector3(-baseVel.Z, 0, baseVel.X).Normalized();
		int pieces = Mathf.Clamp(Mathf.RoundToInt(vol / 0.016f), 3, 14);   // bigger loads break into more clumps
		var parent = GetTree().CurrentScene;
		for (int n = 0; n < pieces; n++)
		{
			// A little spread so the load lands as a loose heap, not one lump.
			Vector3 vel = baseVel * (1f + _rng.RandfRange(-0.07f, 0.07f))
				+ Vector3.Up * _rng.RandfRange(-0.35f, 0.35f)
				+ across * _rng.RandfRange(-0.4f, 0.4f);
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
		float windTarget = _charging ? Mathf.SmoothStep(0f, 1f, _charge) : 0f;
		_wind = Mathf.Lerp(_wind, windTarget, 1f - Mathf.Exp(-(_charging ? 12f : 22f) * dt));
		Apply(dt);
		UpdatePreview(dt);

		_loadMesh.Visible = Load > 0.0005f;
		float f = LoadFraction;
		_loadMesh.Scale = new Vector3(
			(0.8f + 0.15f * f) * Spec.HalfWidth / 0.25f,
			(0.12f + 0.38f * f) * Spec.WallHeight / 0.15f * Mathf.Sqrt(Spec.Capacity / 0.07f),   // a big load heaps up high
			(0.62f + 0.14f * f) * Spec.Length / 0.4f);
	}

	/// <summary>Show where the snow in the scoop would land if you let go now.</summary>
	void UpdatePreview(float dt)
	{
		bool show = _charging && Load > 0.001f && Player != null && Field != null;
		float alpha = show ? Mathf.Clamp(_charge * 6f, 0f, 1f) * 0.75f : 0f;
		_arcMat.AlbedoColor = _arcMat.AlbedoColor with { A = Mathf.Lerp(_arcMat.AlbedoColor.A, alpha, 1f - Mathf.Exp(-14f * dt)) };
		bool visible = _arcMat.AlbedoColor.A > 0.01f && Player != null && Field != null;
		_landRing.Visible = visible;
		foreach (var d in _arcDots) d.Visible = visible;
		if (!visible) return;
		if (!show) return;   // fading out: leave the last arc in place

		// Fly a clump exactly as SnowClump will.
		ThrowStart(_charge, _side, out Vector3 p, out Vector3 v);
		_arcPath.Clear();
		_arcPath.Add(p);
		const float step = 1f / 60f;
		var result = SnowClump.Flight.Flying;
		for (int n = 0; n < 300 && result == SnowClump.Flight.Flying; n++)
		{
			result = SnowClump.Step(Field, ref p, ref v, step);
			_arcPath.Add(p);
		}

		// Dots drift gently along the arc toward the landing spot.
		_arcPhase = (_arcPhase + dt * 1.4f) % 1f;
		int last = _arcPath.Count - 1;
		for (int n = 0; n < _arcDots.Length; n++)
		{
			float t = (n + _arcPhase) / _arcDots.Length;
			float f = Mathf.Lerp(0.12f, 0.97f, t) * last;
			int i = Mathf.Min((int)f, last - 1);
			_arcDots[n].GlobalPosition = _arcPath[i].Lerp(_arcPath[i + 1], f - i);
			// Kept a similar size on screen whether near or far, and smallest at the ends.
			float dist = _arcDots[n].GlobalPosition.DistanceTo(Player.Camera.GlobalPosition);
			float size = (Mathf.Sin(t * Mathf.Pi) * 0.6f + 0.4f) * Mathf.Clamp(dist * 0.32f, 0.6f, 3f);
			_arcDots[n].Scale = Vector3.One * size;
		}

		Vector3 land = _arcPath[last];
		bool wall = land.Z <= SnowField.MinZ + 0.16f && land.Y > Field.SurfaceHeight(land) + 0.05f;
		float ground = Field.SurfaceHeight(land);
		float r = Mathf.Clamp(Mathf.Pow(Load, 1f / 3f) * 2.2f, 0.55f, 1.15f);
		float pulse = 1f + 0.06f * Mathf.Sin(_jiggleT * 5f);
		_landRing.GlobalTransform = new Transform3D(
			wall ? Basis.FromEuler(new Vector3(Mathf.Pi / 2f, 0, 0)).Scaled(Vector3.One * r * pulse) : Basis.FromScale(Vector3.One * r * pulse),
			wall ? land : new Vector3(land.X, ground + 0.03f, land.Z));
	}

	/// <summary>Where the shovel really is: the working pose with no cosmetic wobble.</summary>
	void PlaceBody()
	{
		float b = Mathf.SmoothStep(0f, 1f, _scrapeBlend);
		Vector3 pos = IdlePos.Lerp(ScrapePos, b);
		Vector3 rot = IdleRot.Lerp(ScrapeRot, b);

		// Wind-up: the blade draws back low and across your body, away from where it'll go...
		float w = _wind;
		pos += new Vector3(-0.07f * _side, -0.03f, 0.22f) * w;
		rot += new Vector3(Mathf.DegToRad(-10f), Mathf.DegToRad(24f * _side), Mathf.DegToRad(-8f * _side)) * w;

		// ...then the throw: a flick up and out toward the target that eases back down.
		float flick = Flick;
		float s = _tossSide, pw = 0.6f + 0.4f * _tossPower;
		pos += new Vector3(-0.05f + 0.14f * s, 0.16f * pw, -0.12f - 0.08f * _tossPower) * flick;
		rot += new Vector3(Mathf.DegToRad(48f * pw), Mathf.DegToRad(-6f - 34f * s), Mathf.DegToRad(8f - 10f * s)) * flick;

		// A full scoop sags a little; pulled back toward you if the blade would go into something.
		pos.Y -= 0.04f * LoadFraction;
		pos += new Vector3(0, 0.3f, 1f) * _retract;

		_body.Position = pos;
		_body.Rotation = rot;
		if (Player?.Camera == null || Field == null) return;

		// Your wrists keep a working blade at a shallow, even angle to the ground whichever way
		// you look, so its front edge skims along the surface and catches even thin scraps.
		float tilt = Player.Pitch + rot.X + BladeAngle;                // blade angle in the world
		float corr = Mathf.Clamp(WorkingTilt - tilt, Mathf.DegToRad(-30f), Mathf.DegToRad(30f)) * b * (1f - flick);
		if (Mathf.Abs(corr) > 1e-4f)
		{
			Transform3D local = _body.Transform;
			Vector3 hinge = (local * _bodyBlade.Transform).Origin;
			var turn = new Basis(Vector3.Right, corr);
			_body.Transform = new Transform3D(turn, hinge - turn * hinge) * local;
		}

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
