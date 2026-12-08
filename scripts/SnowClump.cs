using Godot;

namespace SnowDay;

/// <summary>A thrown lump of snow that flies on a ballistic arc and lands as a soft mound.</summary>
public partial class SnowClump : Node3D
{
	public SnowField Field;
	public Ambience Audio;
	public float Mass;   // kg
	public Vector3 Velocity;
	public float Delay;

	static StandardMaterial3D _mat;
	MeshInstance3D _mesh;
	Vector3 _spin;
	float _age;

	public override void _Ready()
	{
		_mat ??= new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.97f, 1f), Roughness = 0.9f };
		float r = Mathf.Clamp(Mathf.Pow(Mass / SnowField.ScoopDensity, 1f / 3f) * 0.6f, 0.06f, 0.2f);
		_mesh = new MeshInstance3D
		{
			Mesh = new SphereMesh { Radius = r, Height = r * 1.6f, RadialSegments = 10, Rings = 6 },
			MaterialOverride = _mat,
			Visible = Delay <= 0f,
		};
		AddChild(_mesh);
		_spin = new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 8f;
	}

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		_age += dt;
		if (_age < Delay) return;
		_mesh.Visible = true;

		_mesh.Rotation += _spin * dt;
		Vector3 p = GlobalPosition;
		switch (Step(Field, ref p, ref Velocity, dt))
		{
			case Flight.Landed: Land(p); return;
			case Flight.Lost: QueueFree(); return;
		}
		GlobalPosition = p;
	}

	public enum Flight { Flying, Landed, Lost }

	/// <summary>
	/// One tick of a clump's flight. Shared by the clumps themselves and the aiming preview, so
	/// the preview shows exactly where the snow will come down.
	/// </summary>
	public static Flight Step(SnowField field, ref Vector3 p, ref Vector3 v, float dt)
	{
		v.Y -= 9.8f * dt;
		v *= 1f - 0.08f * dt;
		p += v * dt;
		// Hit the house: slide down and pile against the wall.
		if (p.Z < SnowField.MinZ && Mathf.Abs(p.X) < SnowField.HouseHalfWidth && p.Y < 5.6f)
		{
			p = new Vector3(p.X, p.Y, SnowField.MinZ + 0.15f);
			return Flight.Landed;
		}
		if (p.Y <= field.SurfaceHeight(p)) return Flight.Landed;
		return p.Y < -3f ? Flight.Lost : Flight.Flying;
	}

	void Land(Vector3 p)
	{
		if (Field.Contains(p))
			Field.Deposit(p, Mass, 0.26f);
		float surface = Field.SurfaceHeight(p);
		Effects.SnowPuff(GetParent(), new Vector3(p.X, surface + 0.05f, p.Z), Mathf.Clamp(Mass / 2.5f, 0.4f, 1.2f));
		Audio?.PlayThump(Mathf.Clamp(Mass / 3f, 0.3f, 1f));
		QueueFree();
	}
}
