using Godot;

namespace SnowDay;

/// <summary>A thrown lump of snow that flies on a ballistic arc and lands as a soft mound.</summary>
public partial class SnowClump : Node3D
{
	public SnowField Field;
	public Ambience Audio;
	public float Volume;
	public Vector3 Velocity;
	public float Delay;

	static StandardMaterial3D _mat;
	MeshInstance3D _mesh;
	Vector3 _spin;
	float _age;

	public override void _Ready()
	{
		_mat ??= new StandardMaterial3D { AlbedoColor = new Color(0.95f, 0.97f, 1f), Roughness = 0.9f };
		float r = Mathf.Clamp(Mathf.Pow(Volume, 1f / 3f) * 0.6f, 0.06f, 0.2f);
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

		Velocity.Y -= 9.8f * dt;
		Velocity *= 1f - 0.08f * dt;
		Vector3 p = GlobalPosition + Velocity * dt;
		_mesh.Rotation += _spin * dt;

		// Hit the house: slide down and pile against the wall.
		if (p.Z < SnowField.MinZ && Mathf.Abs(p.X) < 6.2f && p.Y < 5.6f)
		{
			Land(new Vector3(p.X, p.Y, SnowField.MinZ + 0.15f));
			return;
		}

		GlobalPosition = p;
		if (p.Y <= Field.SurfaceHeight(p)) Land(p);
		else if (p.Y < -3f) QueueFree();
	}

	void Land(Vector3 p)
	{
		if (Field.Contains(p))
			Field.Deposit(p, Volume, 0.26f);
		float surface = Field.SurfaceHeight(p);
		Effects.SnowPuff(GetParent(), new Vector3(p.X, surface + 0.05f, p.Z), Mathf.Clamp(Volume / 0.01f, 0.4f, 1.2f));
		Audio?.PlayThump(Mathf.Clamp(Volume / 0.012f, 0.3f, 1f));
		QueueFree();
	}
}
