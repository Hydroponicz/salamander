using Godot;

namespace SnowDay;

/// <summary>First-person walker: mouse look, gentle head bob, snow-crunch footsteps.</summary>
public partial class Player : CharacterBody3D
{
	public SnowField Field;
	public Ambience Audio;

	public Camera3D Camera { get; private set; }
	public Shovel Shovel { get; private set; }
	public float MouseSensitivity = 0.0022f;

	public bool InputEnabled => GameState.Playing;

	/// <summary>Right-stick look speed in radians per second at full tilt.</summary>
	public float StickLookSpeed = 3.0f;
	public bool InvertStickY;
	public Vector3 FlatForward => new(-Mathf.Sin(_yaw), 0f, -Mathf.Cos(_yaw));
	public Vector3 FlatRight => new(Mathf.Cos(_yaw), 0f, -Mathf.Sin(_yaw));
	public float Pitch => _pitch;
	public float BobPhase => _bobPhase;
	public float BobAmount => _bobAmount;
	/// <summary>Current head-bob offset of the camera (in the body's local space).</summary>
	public Vector3 HeadBob => _headBob;
	Vector3 _headBob;

	const float EyeHeight = 1.62f;
	const float WalkSpeed = 2.7f;

	Node3D _head;
	float _yaw, _pitch;
	float _bobPhase, _bobAmount, _lift;
	int _lastStep;

	public override void _Ready()
	{
		_yaw = Rotation.Y;
		AddChild(new CollisionShape3D
		{
			Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f },
			Position = new Vector3(0, 0.9f, 0),
		});

		_head = new Node3D { Position = new Vector3(0, EyeHeight, 0) };
		AddChild(_head);
		Camera = new Camera3D { Fov = 75f, Near = 0.03f, Far = 400f, Current = true };
		_head.AddChild(Camera);

		Shovel = new Shovel { Player = this, Field = Field, Audio = Audio };
		Camera.AddChild(Shovel);
		FloorSnapLength = 0.2f;
		CollisionLayer = Layers.Player;
		CollisionMask = Layers.Props | Layers.Bounds | Layers.Ground;
	}

	public void SetLook(float yaw, float pitch)
	{
		_yaw = yaw;
		_pitch = pitch;
		Rotation = new Vector3(0, _yaw, 0);
		_head.Rotation = new Vector3(_pitch, 0, 0);
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (e is InputEventMouseMotion mm && InputEnabled)
		{
			_yaw -= mm.Relative.X * MouseSensitivity;
			_pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, Mathf.DegToRad(-80f), Mathf.DegToRad(75f));
			Rotation = new Vector3(0, _yaw, 0);
			_head.Rotation = new Vector3(_pitch, 0, 0);
			Shovel.AddSway(mm.Relative);
		}
	}

	public override void _Process(double delta)
	{
		if (!InputEnabled) return;
		Vector2 look = Input.GetVector("look_left", "look_right", "look_up", "look_down");
		if (look == Vector2.Zero) return;
		// Ease-in curve: fine aim near the centre, quick turns at full tilt.
		look *= look.Length();
		if (InvertStickY) look.Y = -look.Y;
		float dt = (float)delta;
		Vector2 radians = new(look.X * StickLookSpeed * dt, look.Y * StickLookSpeed * 0.7f * dt);
		_yaw -= radians.X;
		_pitch = Mathf.Clamp(_pitch - radians.Y, Mathf.DegToRad(-80f), Mathf.DegToRad(75f));
		Rotation = new Vector3(0, _yaw, 0);
		_head.Rotation = new Vector3(_pitch, 0, 0);
		Shovel.AddSway(radians / MouseSensitivity);
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		Vector2 input = InputEnabled
			? Input.GetVector("move_left", "move_right", "move_forward", "move_back")
			: Vector2.Zero;
		// While winding up a throw you plant your feet: the stick/keys only aim the throw.
		if (Shovel.WindingUp || Input.IsActionJustPressed("toss")) input = Vector2.Zero;
		Vector3 dir = FlatRight * input.X - FlatForward * input.Y;
		if (dir.LengthSquared() > 1f) dir = dir.Normalized();

		// Wading through deep snow, carrying a heavy load and pushing a big pile all slow you down.
		float depth = Field?.DepthAt(GlobalPosition) ?? 0f;
		float footing = Field?.FootingAt(GlobalPosition) ?? 0f;
		float wade = Mathf.Max(0f, depth - footing);   // the fluffy part your boots sink through
		float speed = WalkSpeed * Gear.WalkBonus
			* (1f - Mathf.Clamp(wade / 0.5f, 0f, 0.45f) * Gear.DeepSnowDrag)
			* (1f - Mathf.Clamp(Shovel.Load / 60f, 0f, 0.45f))
			* (1f - 0.35f * Gear.WaxGlide * Shovel.PushFraction);

		Vector3 v = Velocity;
		float k = 1f - Mathf.Exp(-(dir.LengthSquared() > 0.01f ? 9f : 12f) * dt);
		v.X = Mathf.Lerp(v.X, dir.X * speed, k);
		v.Z = Mathf.Lerp(v.Z, dir.Z * speed, k);
		v.Y = IsOnFloor() ? -0.5f : v.Y - 9.8f * dt;
		Velocity = v;
		MoveAndSlide();

		// Head bob and footsteps.
		float hspeed = new Vector2(Velocity.X, Velocity.Z).Length();
		_bobAmount = Mathf.Lerp(_bobAmount, Mathf.Clamp(hspeed / WalkSpeed, 0f, 1f), 1f - Mathf.Exp(-6f * dt));
		_bobPhase += dt * hspeed * 2.4f;
		int step = (int)(_bobPhase / Mathf.Pi);
		if (step != _lastStep)
		{
			_lastStep = step;
			if (hspeed > 0.4f)
			{
				Audio?.PlayCrunch(0.45f + Mathf.Min(depth, 0.5f) * 1.4f);
				// Each step packs the snow under that boot down into a footprint.
				float foot = (step & 1) == 0 ? 0.11f : -0.11f;
				Vector3 heading = new Vector3(Velocity.X, 0, Velocity.Z);
				Field?.PressBoot(GlobalPosition + FlatRight * foot + heading.Normalized() * 0.15f, heading);
			}
		}

		// Your boots pack the snow until it holds you, so you stand a little higher on deep snow.
		_lift = Mathf.Lerp(_lift, Mathf.Min(footing, 1.2f), 1f - Mathf.Exp(-5f * dt));
		float bobY = -Mathf.Abs(Mathf.Sin(_bobPhase)) * 0.035f * _bobAmount;
		float bobX = Mathf.Sin(_bobPhase) * 0.012f * _bobAmount;
		_headBob = new Vector3(bobX, bobY, 0f);
		_head.Position = new Vector3(bobX, EyeHeight + bobY + _lift, 0f);
	}
}
