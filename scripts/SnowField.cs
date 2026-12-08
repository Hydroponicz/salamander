using Godot;

namespace SnowDay;

/// <summary>
/// A deformable field of snow covering the yard. Each grid point stores how deep the snow is
/// (m) and how much it weighs (kg per m² of ground), so its density is mass / depth. Snow is
/// never created or destroyed: a blade carries it, pushes it ahead or shoves it aside; boots pack
/// it down; thrown snow lands somewhere. Fresh snowfall is light and fluffy (~120 kg/m³), wind
/// drifts and the plow berm are denser, and disturbed snow settles at ~260 kg/m³.
/// <para>
/// Snow that gets pushed or thrown is marked "loose" and slumps to a natural angle of repose;
/// undisturbed snow is cohesive and keeps the crisp walls you cut into it. The field is rendered
/// as chunk meshes that are rebuilt only when touched.
/// </para>
/// </summary>
public partial class SnowField : Node3D
{
	public const float Cell = 0.1f;
	public const float CellArea = Cell * Cell;
	const int ChunkCells = 20;
	const float VisibleThreshold = 0.016f;   // thinner snow than this is hidden
	const float ClearedThreshold = 0.025f;   // goal points thinner than this count as clear
	const float ReposeStep = 0.11f;          // max height difference between neighbours for loose snow (~48°: shovelled snow is sticky)

	// Densities (kg/m³).
	public const float FreshDensity = 120f;   // newly fallen snow
	public const float LooseDensity = 260f;   // snow that has been shovelled, pushed or thrown
	public const float PackedDensity = 330f;  // snow under a boot
	public const float PushedDensity = 320f;  // snow bulldozed along in front of a blade gets squeezed together
	public const float ScoopDensity = 280f;   // snow riding in a scoop gets pressed together a bit
	/// <summary>Pushed snow won't stand much taller than this ahead of the blade: it tumbles off the ends instead.</summary>
	const float MaxPileHeight = 0.4f;

	// Yard layout (world units, metres). Kept here so the world builder and gameplay agree.
	public const float MinX = -13f, MaxX = 13f;
	public const float MinZ = -7f, MaxZ = 14f;
	public static readonly Rect2 Driveway = new(-4.5f, -7f, 4f, 15.7f);     // x, z, width, depth (incl. plow berm)
	public static readonly Rect2 FrontWalk = new(2.4f, -6.9f, 1.2f, 12.9f);
	public static readonly Rect2 Sidewalk = new(MinX, 6f, MaxX - MinX, 1.5f);
	public const float StreetZ = 7.5f;

	readonly int _cellsX = Mathf.RoundToInt((MaxX - MinX) / Cell);
	readonly int _cellsZ = Mathf.RoundToInt((MaxZ - MinZ) / Cell);
	int _px, _pz;
	float[] _h;      // depth (m)
	float[] _m;      // mass (kg per m² of ground)
	float[] _loose;  // depth of the loose top layer that can slump (m)
	bool[] _blocked; // under the blade right now: settling snow can't flow in there
	readonly System.Collections.Generic.List<int> _blockedIdx = new();
	bool[] _goal;
	int[] _goalIdx;
	bool[] _solid;   // grid points inside solid objects: no snow can be there
	bool[] _nearWall;   // open grid points tight against a solid object or the house wall

	/// <summary>The house's front wall runs along the back edge of the yard (z = MinZ) for |x| below this.</summary>
	public const float HouseHalfWidth = 6.2f;
	/// <summary>How close to a wall the blade's edge can scrape, even though the blade itself is stopped a little short.</summary>
	public const float WallReach = 0.17f;

	/// <summary>Ground footprint of a solid object: a circle (Radius &gt; 0) or an oriented box.</summary>
	public struct Footprint
	{
		public Vector2 Center;
		public Vector2 AxisX;     // box: unit direction of its local X on the ground
		public Vector2 HalfSize;  // box: half extents along local X and Z
		public float Radius;      // circle radius, or 0 for a box

		public bool Contains(Vector2 p)
		{
			Vector2 d = p - Center;
			if (Radius > 0f) return d.LengthSquared() < Radius * Radius;
			float a = d.Dot(AxisX);
			float b = d.Dot(new Vector2(-AxisX.Y, AxisX.X));
			return Mathf.Abs(a) < HalfSize.X && Mathf.Abs(b) < HalfSize.Y;
		}

		public float BoundingRadius => Radius > 0f ? Radius : HalfSize.Length();
	}

	int _chunksX, _chunksZ;
	MeshInstance3D[] _chunkNodes;
	ArrayMesh[] _chunkMeshes;
	bool[] _dirty;
	bool _anyDirty;

	// Region where loose snow may still be settling.
	bool _relaxActive;
	int _ri0, _ri1, _rj0, _rj1;
	int _relaxFrames;

	float _recountTimer;

	public float ClearedFraction { get; private set; }
	public static ShaderMaterial SnowMaterial { get; private set; }

	public override void _Ready()
	{
		_px = _cellsX + 1;
		_pz = _cellsZ + 1;
		_h = new float[_px * _pz];
		_m = new float[_px * _pz];
		_blocked = new bool[_px * _pz];
		_loose = new float[_px * _pz];
		_goal = new bool[_px * _pz];
		_solid = new bool[_px * _pz];
		_nearWall = new bool[_px * _pz];

		var goalList = new System.Collections.Generic.List<int>();
		for (int j = 0; j < _pz; j++)
		for (int i = 0; i < _px; i++)
		{
			var p = new Vector2(MinX + i * Cell, MinZ + j * Cell);
			bool g = Inside(Driveway, p) || Inside(FrontWalk, p) || Inside(Sidewalk, p);
			_goal[Idx(i, j)] = g;
			if (g) goalList.Add(Idx(i, j));
		}
		_goalIdx = goalList.ToArray();

		SnowMaterial ??= CreateSnowMaterial();

		_chunksX = (_cellsX + ChunkCells - 1) / ChunkCells;
		_chunksZ = (_cellsZ + ChunkCells - 1) / ChunkCells;
		_chunkNodes = new MeshInstance3D[_chunksX * _chunksZ];
		_chunkMeshes = new ArrayMesh[_chunksX * _chunksZ];
		_dirty = new bool[_chunksX * _chunksZ];
		for (int c = 0; c < _chunkNodes.Length; c++)
		{
			_chunkMeshes[c] = new ArrayMesh();
			_chunkNodes[c] = new MeshInstance3D { Mesh = _chunkMeshes[c], MaterialOverride = SnowMaterial };
			AddChild(_chunkNodes[c]);
		}
	}

	/// <summary>Mark the grid points covered by solid objects. Call before <see cref="Generate"/>.</summary>
	public void SetSolids(System.Collections.Generic.IEnumerable<Footprint> footprints)
	{
		System.Array.Clear(_solid);
		foreach (var f in footprints)
		{
			GridBounds(new Vector3(f.Center.X, 0, f.Center.Y), f.BoundingRadius + Cell, out int i0, out int i1, out int j0, out int j1);
			for (int j = j0; j <= j1; j++)
			for (int i = i0; i <= i1; i++)
				if (f.Contains(new Vector2(MinX + i * Cell, MinZ + j * Cell)))
					_solid[Idx(i, j)] = true;
		}

		// The strip of ground hugging a wall, post or trunk. The blade is held back from going
		// into things (and the garage door trim stands proud of the wall), so its edge is allowed
		// to reach a little further here: you can scrape right into the corner like with a real shovel.
		System.Array.Clear(_nearWall);
		int r = Mathf.CeilToInt(0.2f / Cell);
		for (int j = 0; j < _pz; j++)
		for (int i = 0; i < _px; i++)
		{
			int k = Idx(i, j);
			if (_solid[k]) continue;
			bool near = j <= r && Mathf.Abs(MinX + i * Cell) < HouseHalfWidth;
			for (int dj = -r; dj <= r && !near; dj++)
			for (int di = -r; di <= r && !near; di++)
			{
				int ii = i + di, jj = j + dj;
				if (ii < 0 || jj < 0 || ii >= _px || jj >= _pz) continue;
				near = _solid[Idx(ii, jj)];
			}
			_nearWall[k] = near;
		}
	}

	/// <summary>Is there a solid object at this world position?</summary>
	public bool IsSolid(Vector3 p)
	{
		if (!Contains(p)) return false;
		int i = Mathf.Clamp(Mathf.RoundToInt((p.X - MinX) / Cell), 0, _px - 1);
		int j = Mathf.Clamp(Mathf.RoundToInt((p.Z - MinZ) / Cell), 0, _pz - 1);
		return _solid[Idx(i, j)];
	}

	/// <summary>Can snow travel in a straight line between two grid points without passing through a solid?</summary>
	bool ClearPath(float x0, float z0, float x1, float z1)
	{
		float dx = x1 - x0, dz = z1 - z0;
		int steps = Mathf.CeilToInt(Mathf.Sqrt(dx * dx + dz * dz) / (Cell * 0.5f));
		for (int s = 1; s <= steps; s++)
		{
			float t = (float)s / steps;
			int i = Mathf.Clamp(Mathf.RoundToInt((x0 + dx * t - MinX) / Cell), 0, _px - 1);
			int j = Mathf.Clamp(Mathf.RoundToInt((z0 + dz * t - MinZ) / Cell), 0, _pz - 1);
			if (_solid[Idx(i, j)]) return false;
		}
		return true;
	}

	static bool Inside(Rect2 r, Vector2 p) =>
		p.X >= r.Position.X && p.X <= r.End.X && p.Y >= r.Position.Y && p.Y <= r.End.Y;

	int Idx(int i, int j) => j * _px + i;

	/// <summary>Lay down a fresh blanket of snow.</summary>
	public void Generate(int seed)
	{
		var broad = new FastNoiseLite { Seed = seed, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.07f };
		var fine = new FastNoiseLite { Seed = seed + 17, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth, Frequency = 0.45f };
		for (int j = 0; j < _pz; j++)
		for (int i = 0; i < _px; i++)
		{
			float x = MinX + i * Cell, z = MinZ + j * Cell;
			int k = Idx(i, j);
			float rho = FreshDensity;
			_h[k] = _solid[k] ? 0f : InitialSnow(x, z, broad, fine, out rho);
			_m[k] = _h[k] * rho;
			_loose[k] = 0f;
		}
		_relaxActive = false;
		MarkAllDirty();
		Recount();
	}

	/// <summary>Depth (m) and density (kg/m³) of the overnight snow at a point.</summary>
	static float InitialSnow(float x, float z, FastNoiseLite broad, FastNoiseLite fine, out float rho)
	{
		rho = FreshDensity + 12f * fine.GetNoise2D(x * 0.7f, z * 0.7f);
		if (z > StreetZ + 1.25f) return 0f; // the plow has been by

		float h = 0.27f + 0.045f * broad.GetNoise2D(x, z) + 0.012f * fine.GetNoise2D(x, z);
		float drift = 0.2f * Mathf.Exp(-(z - MinZ) / 1.1f)          // drift against the house and back fence
			+ 0.14f * Mathf.Exp(-(MaxX - Mathf.Abs(x)) / 0.9f);     // drifts along the side fences
		h += drift;
		rho += 450f * drift;   // wind packs drifts harder than the open snow

		if (z > StreetZ - 0.1f)
		{
			// The snowplow berm across the end of the driveway, with the street scraped clean behind it.
			float t = Mathf.Clamp((z - (StreetZ - 0.1f)) / 1.35f, 0f, 1f);
			float bump = Mathf.Sin(t * Mathf.Pi);
			h = Mathf.Lerp(h, 0f, t) + bump * (0.36f + 0.1f * broad.GetNoise2D(x * 3f, 7f));
			rho = Mathf.Lerp(rho, 420f, Mathf.Clamp(bump * 1.5f, 0f, 1f));   // heavy, chunky plow snow
		}
		return Mathf.Max(h, 0f);
	}

	// ---------------------------------------------------------------- queries

	public bool Contains(Vector3 p) => p.X >= MinX && p.X <= MaxX && p.Z >= MinZ && p.Z <= MaxZ;

	/// <summary>Snow depth at a world position (bilinear), 0 outside the field.</summary>
	public float DepthAt(Vector3 p)
	{
		if (!Contains(p)) return 0f;
		float fx = (p.X - MinX) / Cell, fz = (p.Z - MinZ) / Cell;
		int i = Mathf.Clamp((int)fx, 0, _px - 2), j = Mathf.Clamp((int)fz, 0, _pz - 2);
		float tx = Mathf.Clamp(fx - i, 0f, 1f), tz = Mathf.Clamp(fz - j, 0f, 1f);
		float a = Mathf.Lerp(_h[Idx(i, j)], _h[Idx(i + 1, j)], tx);
		float b = Mathf.Lerp(_h[Idx(i, j + 1)], _h[Idx(i + 1, j + 1)], tx);
		return Mathf.Lerp(a, b, tz);
	}

	/// <summary>Height of the visible surface (snow or ground) at a world position.</summary>
	public float SurfaceHeight(Vector3 p)
	{
		if (Contains(p)) return DepthAt(p);
		bool street = p.Z > StreetZ && p.Z < 14.5f;
		return street ? 0f : 0.24f;
	}

	/// <summary>
	/// How high you stand on the snow at a world position: the snow under a boot packs down until
	/// it's firm enough to hold you.
	/// </summary>
	public float FootingAt(Vector3 p)
	{
		if (!Contains(p)) return 0f;
		int i = Mathf.Clamp(Mathf.RoundToInt((p.X - MinX) / Cell), 0, _px - 1);
		int j = Mathf.Clamp(Mathf.RoundToInt((p.Z - MinZ) / Cell), 0, _pz - 1);
		int k = Idx(i, j);
		return Mathf.Min(_h[k], _m[k] / PackedDensity);
	}

	/// <summary>Mass (kg) of loose snow in a box ahead of a blade: the pile you're pushing.</summary>
	public float LooseMassAhead(Vector3 front, Vector3 forward, float halfWidth, float depth)
	{
		forward.Y = 0;
		forward = forward.Normalized();
		var right = new Vector3(-forward.Z, 0, forward.X);
		GridBounds(front + forward * (depth * 0.5f), depth * 0.5f + halfWidth, out int i0, out int i1, out int j0, out int j1);
		float mass = 0f;
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			int k = Idx(i, j);
			if (_loose[k] <= 1e-4f || _h[k] <= 1e-4f) continue;
			var d = new Vector3(MinX + i * Cell - front.X, 0, MinZ + j * Cell - front.Z);
			float u = d.Dot(forward);
			if (u < -Cell || u > depth || Mathf.Abs(d.Dot(right)) > halfWidth) continue;
			mass += _loose[k] * (_m[k] / _h[k]) * CellArea;
		}
		return mass;
	}

	/// <summary>Total mass of snow in the yard (kg): handy for checking nothing is lost.</summary>
	public float TotalMass()
	{
		double sum = 0;
		foreach (float m in _m) sum += m;
		return (float)(sum * CellArea);
	}

	/// <summary>Height of the solid ground (lawn, pavement or the packed snow beyond the yard).</summary>
	public float GroundHeight(Vector3 p) => Contains(p) ? 0.012f : SurfaceHeight(p);

	// ---------------------------------------------------------------- editing

	/// <summary>Where a blade was: the underside plane and its in-plane axes.</summary>
	public struct BladeFrame
	{
		public Vector3 Center, Up, Across, Back;

		/// <summary>Blade-plane coordinates of the point on the blade directly above (x, z).</summary>
		public bool Local(float x, float z, out float a, out float b)
		{
			a = b = 0f;
			if (Up.Y < 0.2f) return false;
			float y = Center.Y - (Up.X * (x - Center.X) + Up.Z * (z - Center.Z)) / Up.Y;
			var d = new Vector3(x, y, z) - Center;
			a = d.Dot(Across);
			b = d.Dot(Back);
			return true;
		}
	}

	/// <summary>
	/// Run a (possibly tilted) blade through the snow. The blade is a rectangle on the plane
	/// through <paramref name="center"/> with normal <paramref name="up"/>, spanning
	/// ±<paramref name="halfWidth"/> along <paramref name="across"/> and
	/// [<paramref name="backMin"/>, <paramref name="backMax"/>] along <paramref name="back"/>.
	/// Snow above its underside (down to <paramref name="bite"/> below it, never below the ground)
	/// has to go somewhere, and where depends on how the blade met it:
	/// <list type="bullet">
	/// <item>through the open front edge, or the blade set down on it: it rides into the scoop,
	/// up to <paramref name="room"/> kg; once the scoop is full it's bulldozed along ahead of the
	/// front edge, so a pile builds up in front of the blade and travels with it;</item>
	/// <item>hit by a side wall: it's shoved out beside the blade;</item>
	/// <item>hit by the back wall (pulling the shovel back): it's dragged along behind.</item>
	/// </list>
	/// Snow that can't go where it's pushed (a wall, a post, the edge of the yard, or a pile
	/// already as tall as snow will stand) squeezes out around the ends of the blade instead.
	/// Nothing is lost: every kilogram cut ends up in the scoop or back in the field.
	/// </summary>
	/// <returns>Mass of snow the blade moved (kg).</returns>
	public float CutUnderBlade(Vector3 center, Vector3 up, Vector3 across, Vector3 back,
		float halfWidth, float backMin, float backMax, float bite,
		BladeFrame? previous, float room, out float scooped, out float shoved)
	{
		scooped = shoved = 0f;
		ReleaseBlade();
		if (up.Y < 0.2f) return 0f;
		float reach = halfWidth + Mathf.Max(Mathf.Abs(backMin), Mathf.Abs(backMax)) + WallReach + Cell;
		GridBounds(center, reach, out int i0, out int i1, out int j0, out int j1);
		if (i0 > i1 || j0 > j1) return 0f;

		var frame = new BladeFrame { Center = center, Up = up, Across = across, Back = back };
		float moved = 0f;
		_pushed.Clear();
		int ci0 = int.MaxValue, ci1 = -1, cj0 = int.MaxValue, cj1 = -1;
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			float x = MinX + i * Cell, z = MinZ + j * Cell;
			if (!frame.Local(x, z, out float a, out float bk)) continue;
			int k = Idx(i, j);
			if (!UnderBlade(k, a, bk, halfWidth, backMin, backMax)) continue;
			_blocked[k] = true;
			_blockedIdx.Add(k);

			// Height of the blade's underside directly above this grid point.
			float y = center.Y - (up.X * (x - center.X) + up.Z * (z - center.Z)) / up.Y;
			float floor = Mathf.Max(0f, y - bite);
			if (_h[k] <= floor) continue;
			// The column is cut at the blade: the part above goes, carrying its share of the mass.
			float cutMass = (_h[k] - floor) / _h[k] * _m[k] * CellArea;
			_m[k] = floor > 0f ? _m[k] - cutMass / CellArea : 0f;
			_h[k] = floor;
			_loose[k] = Mathf.Min(_loose[k], floor);
			moved += cutMass;
			ci0 = Mathf.Min(ci0, i); ci1 = Mathf.Max(ci1, i);
			cj0 = Mathf.Min(cj0, j); cj1 = Mathf.Max(cj1, j);

			// Where was this spot relative to the blade last tick? Ahead of the front edge (or
			// already under the blade, which came down on it): it rides up into the scoop. Beside
			// or behind: a side wall or the back wall ran into it.
			var dir = Push.Ahead;
			if (previous is BladeFrame prev && prev.Local(x, z, out float pa, out float pb))
			{
				bool front = pb < backMin || (Mathf.Abs(pa) <= halfWidth + Cell && pb <= backMax + Cell);
				if (!front) dir = Mathf.Abs(pa) > halfWidth ? (pa > 0f ? Push.Right : Push.Left) : Push.Behind;
			}
			if (dir == Push.Ahead)
			{
				float take = Mathf.Min(cutMass, room);
				room -= take;
				scooped += take;
				cutMass -= take;
			}
			if (cutMass > 1e-6f) _pushed.Add((k, a, bk, dir, cutMass));
		}
		if (moved > 0f) MarkDirty(ci0, ci1, cj0, cj1);

		// Everything that didn't fit in the scoop is put back down just outside the blade.
		foreach (var (k, a, bk, dir, mass) in _pushed)
		{
			shoved += mass;
			int to = PushTarget(frame, a, bk, dir, halfWidth, backMin, backMax, mass);
			AddSnow(to >= 0 ? to : k, mass, PushedDensity);
		}
		return moved;
	}

	enum Push { Ahead, Left, Right, Behind }
	readonly System.Collections.Generic.List<(int k, float a, float bk, Push dir, float mass)> _pushed = new();

	/// <summary>Is grid point <paramref name="k"/> (at blade coordinates a, bk) under the blade?</summary>
	bool UnderBlade(int k, float a, float bk, float halfWidth, float backMin, float backMax)
	{
		if (Mathf.Abs(a) > halfWidth || bk > backMax) return false;
		// Just ahead of the front edge only counts where it's tucked against a wall: the blade is
		// stopped a little short of walls, but its edge scrapes right into the corner.
		return bk >= backMin || (bk >= backMin - WallReach && _nearWall[k]);
	}

	/// <summary>
	/// The grid point just outside the blade where snow pushed in direction <paramref name="dir"/>
	/// from (a, bk) ends up, or -1 if there's nowhere for it to go.
	/// </summary>
	int PushTarget(BladeFrame frame, float a, float bk, Push dir, float halfWidth, float backMin, float backMax, float mass)
	{
		float side = a >= 0f ? 1f : -1f;
		int best = -1;
		float bestH = float.MaxValue;
		// Try where it's pushed first, then the ways it could squeeze out instead.
		for (int option = 0; option < 3; option++)
		{
			Push d = dir;
			if (option > 0)
			{
				if (dir == Push.Ahead || dir == Push.Behind) d = option == 1 ? (side > 0f ? Push.Right : Push.Left) : (side > 0f ? Push.Left : Push.Right);
				else d = option == 1 ? Push.Ahead : (dir == Push.Left ? Push.Right : Push.Left);
			}
			// Snow tumbling off the end of a pile rolls out a little way, clear of the blade's path.
			float spill = d != dir && dir == Push.Ahead ? 0.12f : 0f;
			for (int n = 0; n < 3; n++)
			{
				float step = 0.06f + spill + n * Cell;
				float ta = a, tb = bk;
				switch (d)
				{
					case Push.Ahead: tb = backMin - step; break;
					case Push.Behind: tb = backMax + step; break;
					case Push.Left: ta = -halfWidth - step; tb = Mathf.Max(bk, backMin); break;
					case Push.Right: ta = halfWidth + step; tb = Mathf.Max(bk, backMin); break;
				}
				Vector3 w = frame.Center + frame.Across * ta + frame.Back * tb;
				int i = Mathf.RoundToInt((w.X - MinX) / Cell), j = Mathf.RoundToInt((w.Z - MinZ) / Cell);
				if (i < 0 || j < 0 || i >= _px || j >= _pz) break;   // the edge of the yard
				int k = Idx(i, j);
				if (_solid[k]) break;                                 // a wall or post in the way
				if (!frame.Local(MinX + i * Cell, MinZ + j * Cell, out float la, out float lb)) break;
				if (UnderBlade(k, la, lb, halfWidth, backMin, backMax)) continue;
				float after = _h[k] + mass / CellArea / PushedDensity;
				if (after <= MaxPileHeight) return k;
				if (_h[k] < bestH) { bestH = _h[k]; best = k; }
				break;   // the pile here is as tall as it gets: try squeezing out somewhere else
			}
		}
		return best;
	}

	/// <summary>
	/// Add <paramref name="mass"/> kg of loose snow, at a given density, around one grid point:
	/// half on it and the rest on its open neighbours, so it lands as a lump rather than a spike.
	/// </summary>
	void AddSnow(int k, float mass, float density)
	{
		int i = k % _px, j = k / _px;
		float total = 2f;
		for (int n = 0; n < 4; n++)
			if (OpenNeighbour(i, j, n, out _)) total += 0.5f;
		AddAt(k, mass * 2f / total, density);
		for (int n = 0; n < 4; n++)
			if (OpenNeighbour(i, j, n, out int nk)) AddAt(nk, mass * 0.5f / total, density);
		MarkDirty(i - 1, i + 1, j - 1, j + 1);
		WakeRelax(i - 1, i + 1, j - 1, j + 1);
	}

	bool OpenNeighbour(int i, int j, int n, out int k)
	{
		int ii = i + (n == 0 ? -1 : n == 1 ? 1 : 0), jj = j + (n == 2 ? -1 : n == 3 ? 1 : 0);
		k = -1;
		if (ii < 0 || jj < 0 || ii >= _px || jj >= _pz) return false;
		k = Idx(ii, jj);
		return !_solid[k] && !_blocked[k];
	}

	void AddAt(int k, float mass, float density)
	{
		float dh = mass / CellArea / density;
		_h[k] += dh;
		_m[k] += mass / CellArea;
		_loose[k] += dh;
	}

	/// <summary>The blade has lifted: settling snow may flow back where it was.</summary>
	public void ReleaseBlade()
	{
		foreach (int k in _blockedIdx) _blocked[k] = false;
		_blockedIdx.Clear();
	}

	/// <summary>
	/// A boot coming down: the snow under it packs firm (its mass stays, its depth shrinks),
	/// leaving a footprint.
	/// </summary>
	public void PressBoot(Vector3 p, Vector3 forward)
	{
		forward.Y = 0;
		if (forward.LengthSquared() < 1e-6f) return;
		forward = forward.Normalized();
		var right = new Vector3(-forward.Z, 0, forward.X);
		GridBounds(p, 0.2f, out int i0, out int i1, out int j0, out int j1);
		bool any = false;
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			var d = new Vector3(MinX + i * Cell - p.X, 0, MinZ + j * Cell - p.Z);
			float u = d.Dot(forward) / 0.16f, v = d.Dot(right) / 0.075f;
			if (u * u + v * v > 1f) continue;
			int k = Idx(i, j);
			float packed = _m[k] / PackedDensity;
			if (packed >= _h[k] - 0.003f) continue;
			_h[k] = packed;
			_loose[k] = Mathf.Min(_loose[k], packed);
			any = true;
		}
		if (any) MarkDirty(i0, i1, j0, j1);
	}

	/// <summary>
	/// Remove all snow under an oriented blade rectangle and return its mass in kg.
	/// (A quick, simple version used by the scripted demo.)
	/// </summary>
	public float Scrape(Vector3 center, Vector3 forward, float halfWidth, float halfDepth)
	{
		forward.Y = 0;
		forward = forward.Normalized();
		var right = new Vector3(-forward.Z, 0, forward.X);
		float moved = 0f;

		float reach = halfWidth + halfDepth + Cell;
		GridBounds(center, reach, out int i0, out int i1, out int j0, out int j1);
		if (i0 > i1 || j0 > j1) return 0f;

		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			var d = new Vector3(MinX + i * Cell - center.X, 0, MinZ + j * Cell - center.Z);
			if (Mathf.Abs(d.Dot(forward)) > halfDepth || Mathf.Abs(d.Dot(right)) > halfWidth) continue;
			int k = Idx(i, j);
			if (_h[k] <= 0f) continue;
			moved += _m[k] * CellArea;
			_h[k] = 0f;
			_m[k] = 0f;
			_loose[k] = 0f;
		}
		if (moved > 0f) MarkDirty(i0, i1, j0, j1);
		return moved;
	}

	/// <summary>Drop <paramref name="mass"/> kg of snow, spread in a soft mound.</summary>
	public void Deposit(Vector3 center, float mass, float radius)
	{
		GridBounds(center, radius * 1.8f, out int i0, out int i1, out int j0, out int j1);
		if (i0 > i1 || j0 > j1) return;
		float inv = 1f / (radius * radius * 0.5f);
		// Snow can't go past the edge of the yard (the house wall, the street): start just inside.
		center.X = Mathf.Clamp(center.X, MinX + Cell, MaxX - Cell);
		center.Z = Mathf.Clamp(center.Z, MinZ + Cell, MaxZ - Cell);
		// If the centre is inside something solid, spread from the nearest open point instead.
		Vector3 from = NearestOpen(center, radius * 2f);
		float sum = 0f;
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
			sum += DepositWeight(i, j, center, from, inv);
		if (sum <= 1e-6f) return;
		float scale = mass / sum / CellArea;   // kg per m² per unit weight
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			float add = DepositWeight(i, j, center, from, inv) * scale;
			if (add <= 0f) continue;
			int k = Idx(i, j);
			float dh = add / LooseDensity;
			_h[k] += dh;
			_m[k] += add;
			_loose[k] += dh;
		}
		MarkDirty(i0, i1, j0, j1);
		WakeRelax(i0, i1, j0, j1);
	}

	float DepositWeight(int i, int j, Vector3 center, Vector3 from, float inv)
	{
		if (_solid[Idx(i, j)]) return 0f;
		float x = MinX + i * Cell, z = MinZ + j * Cell;
		float dx = x - center.X, dz = z - center.Z;
		float w = Mathf.Exp(-(dx * dx + dz * dz) * inv);
		if (w < 1e-4f || !ClearPath(from.X, from.Z, x, z)) return 0f;
		return w;
	}

	/// <summary>The closest grid point to <paramref name="p"/> that isn't inside a solid object.</summary>
	Vector3 NearestOpen(Vector3 p, float search)
	{
		if (!IsSolid(p)) return p;
		GridBounds(p, search, out int i0, out int i1, out int j0, out int j1);
		float best = float.MaxValue;
		Vector3 result = p;
		for (int j = j0; j <= j1; j++)
		for (int i = i0; i <= i1; i++)
		{
			if (_solid[Idx(i, j)]) continue;
			float x = MinX + i * Cell, z = MinZ + j * Cell;
			float d = (x - p.X) * (x - p.X) + (z - p.Z) * (z - p.Z);
			if (d < best) { best = d; result = new Vector3(x, p.Y, z); }
		}
		return result;
	}

	void GridBounds(Vector3 c, float r, out int i0, out int i1, out int j0, out int j1)
	{
		i0 = Mathf.Max(0, Mathf.FloorToInt((c.X - r - MinX) / Cell));
		i1 = Mathf.Min(_px - 1, Mathf.CeilToInt((c.X + r - MinX) / Cell));
		j0 = Mathf.Max(0, Mathf.FloorToInt((c.Z - r - MinZ) / Cell));
		j1 = Mathf.Min(_pz - 1, Mathf.CeilToInt((c.Z + r - MinZ) / Cell));
	}

	// ---------------------------------------------------------------- settling

	void WakeRelax(int i0, int i1, int j0, int j1)
	{
		const int pad = 4;
		i0 = Mathf.Max(0, i0 - pad); i1 = Mathf.Min(_px - 1, i1 + pad);
		j0 = Mathf.Max(0, j0 - pad); j1 = Mathf.Min(_pz - 1, j1 + pad);
		if (!_relaxActive)
		{
			_ri0 = i0; _ri1 = i1; _rj0 = j0; _rj1 = j1;
			_relaxActive = true;
		}
		else
		{
			_ri0 = Mathf.Min(_ri0, i0); _ri1 = Mathf.Max(_ri1, i1);
			_rj0 = Mathf.Min(_rj0, j0); _rj1 = Mathf.Max(_rj1, j1);
		}
		_relaxFrames = 0;
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!_relaxActive) return;
		float movedTotal = 0f;
		for (int iter = 0; iter < 3; iter++)
			movedTotal += RelaxPass();
		_relaxFrames++;
		if (movedTotal > 0f)
		{
			MarkDirty(_ri0 - 1, _ri1 + 1, _rj0 - 1, _rj1 + 1);
			// Let the active region creep outward while snow is still flowing.
			_ri0 = Mathf.Max(0, _ri0 - 1); _ri1 = Mathf.Min(_px - 1, _ri1 + 1);
			_rj0 = Mathf.Max(0, _rj0 - 1); _rj1 = Mathf.Min(_pz - 1, _rj1 + 1);
		}
		if (movedTotal < 1e-5f || _relaxFrames > 240) _relaxActive = false;
	}

	float RelaxPass()
	{
		float moved = 0f;
		for (int j = _rj0; j <= _rj1; j++)
		for (int i = _ri0; i <= _ri1; i++)
		{
			int k = Idx(i, j);
			if (_loose[k] <= 1e-5f) continue;
			if (i > 0) moved += Slump(k, k - 1);
			if (i < _px - 1) moved += Slump(k, k + 1);
			if (j > 0) moved += Slump(k, k - _px);
			if (j < _pz - 1) moved += Slump(k, k + _px);
		}
		return moved;
	}

	float Slump(int from, int to)
	{
		if (_solid[to] || _blocked[to]) return 0f;
		float diff = _h[from] - _h[to];
		if (diff <= ReposeStep) return 0f;
		float amt = Mathf.Min((diff - ReposeStep) * 0.25f, _loose[from]);
		if (amt <= 0f) return 0f;
		// The slice that slides carries its share of the column's mass.
		float mass = _m[from] * amt / _h[from];
		_h[from] -= amt; _loose[from] -= amt; _m[from] -= mass;
		if (_h[from] <= 1e-6f) { _h[from] = 0f; _m[from] = 0f; _loose[from] = 0f; }
		_h[to] += amt; _loose[to] += amt; _m[to] += mass;
		return amt;
	}

	// ---------------------------------------------------------------- progress

	void Recount()
	{
		int clear = 0;
		foreach (int k in _goalIdx)
			if (_h[k] < ClearedThreshold) clear++;
		ClearedFraction = _goalIdx.Length == 0 ? 0f : (float)clear / _goalIdx.Length;
	}

	// ---------------------------------------------------------------- meshing

	/// <summary>Debug: clear every bit of snow the job asks for, at once.</summary>
	public void DebugClearGoal()
	{
		foreach (int k in _goalIdx)
		{
			_h[k] = 0f;
			_m[k] = 0f;
			_loose[k] = 0f;
		}
		MarkAllDirty();
		Recount();
	}

	void MarkAllDirty()
	{
		for (int c = 0; c < _dirty.Length; c++) _dirty[c] = true;
		_anyDirty = true;
	}

	void MarkDirty(int i0, int i1, int j0, int j1)
	{
		// Normals read one point beyond, so pad by one before mapping to chunks.
		int ci0 = Mathf.Clamp((i0 - 1) / ChunkCells, 0, _chunksX - 1);
		int ci1 = Mathf.Clamp((i1 + 1) / ChunkCells, 0, _chunksX - 1);
		int cj0 = Mathf.Clamp((j0 - 1) / ChunkCells, 0, _chunksZ - 1);
		int cj1 = Mathf.Clamp((j1 + 1) / ChunkCells, 0, _chunksZ - 1);
		for (int cj = cj0; cj <= cj1; cj++)
		for (int ci = ci0; ci <= ci1; ci++)
			_dirty[cj * _chunksX + ci] = true;
		_anyDirty = true;
	}

	public override void _Process(double delta)
	{
		_recountTimer -= (float)delta;
		if (_recountTimer <= 0f)
		{
			_recountTimer = 0.2f;
			Recount();
		}

		if (!_anyDirty) return;
		_anyDirty = false;
		for (int cj = 0; cj < _chunksZ; cj++)
		for (int ci = 0; ci < _chunksX; ci++)
		{
			int c = cj * _chunksX + ci;
			if (!_dirty[c]) continue;
			_dirty[c] = false;
			BuildChunk(ci, cj);
		}
	}

	float DisplayY(int i, int j)
	{
		i = Mathf.Clamp(i, 0, _px - 1);
		j = Mathf.Clamp(j, 0, _pz - 1);
		float h = _h[Idx(i, j)];
		return h > VisibleThreshold ? h : -0.08f;
	}

	void BuildChunk(int ci, int cj)
	{
		int i0 = ci * ChunkCells, j0 = cj * ChunkCells;
		int nx = Mathf.Min(ChunkCells, _cellsX - i0);
		int nz = Mathf.Min(ChunkCells, _cellsZ - j0);
		var mesh = _chunkMeshes[cj * _chunksX + ci];
		mesh.ClearSurfaces();

		// Skip chunks that are entirely cleared.
		bool any = false;
		for (int j = 0; j <= nz && !any; j++)
		for (int i = 0; i <= nx; i++)
			if (_h[Idx(i0 + i, j0 + j)] > VisibleThreshold) { any = true; break; }
		if (!any) return;

		int vx = nx + 1, vz = nz + 1;
		var verts = new Vector3[vx * vz];
		var norms = new Vector3[vx * vz];
		var colors = new Color[vx * vz];
		for (int j = 0; j < vz; j++)
		for (int i = 0; i < vx; i++)
		{
			int gi = i0 + i, gj = j0 + j;
			int v = j * vx + i;
			verts[v] = new Vector3(MinX + gi * Cell, DisplayY(gi, gj), MinZ + gj * Cell);
			float hl = DisplayY(gi - 1, gj), hr = DisplayY(gi + 1, gj);
			float hd = DisplayY(gi, gj - 1), hu = DisplayY(gi, gj + 1);
			norms[v] = new Vector3(hl - hr, 2f * Cell, hd - hu).Normalized();
			// Red channel: how packed the snow is, so trodden and shovelled snow looks firmer.
			int k = Idx(Mathf.Min(gi, _px - 1), Mathf.Min(gj, _pz - 1));
			float rho = _h[k] > 1e-4f ? _m[k] / _h[k] : FreshDensity;
			colors[v] = new Color(Mathf.Clamp((rho - 150f) / 220f, 0f, 1f), 0f, 0f);
		}

		var idx = new int[nx * nz * 6];
		int t = 0;
		for (int j = 0; j < nz; j++)
		for (int i = 0; i < nx; i++)
		{
			int a = j * vx + i, b = a + 1, c = a + vx, d = c + 1;
			idx[t++] = a; idx[t++] = b; idx[t++] = c;
			idx[t++] = b; idx[t++] = d; idx[t++] = c;
		}

		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		arrays[(int)Mesh.ArrayType.Normal] = norms;
		arrays[(int)Mesh.ArrayType.Color] = colors;
		arrays[(int)Mesh.ArrayType.Index] = idx;
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
	}

	static ShaderMaterial CreateSnowMaterial()
	{
		var shader = new Shader
		{
			Code = @"
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 snow_color : source_color = vec3(0.94, 0.96, 1.0);
uniform vec3 shade_color : source_color = vec3(0.70, 0.79, 0.94);

varying vec3 world_pos;
varying vec3 world_normal;
varying float packed;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	packed = COLOR.r;
}

float hash13(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

void fragment() {
	float up = clamp(normalize(world_normal).y, 0.0, 1.0);
	vec3 col = mix(shade_color, snow_color, smoothstep(0.3, 0.95, up));
	col *= 0.975 + 0.025 * hash13(floor(world_pos * 37.0));
	// Packed snow is a touch greyer and bluer, and smoother.
	col = mix(col, col * vec3(0.86, 0.9, 0.97), packed * 0.7);
	ALBEDO = col;
	ROUGHNESS = 0.82 - 0.18 * packed;
	SPECULAR = 0.35;
	BACKLIGHT = vec3(0.12, 0.14, 0.18);

	// Tiny glints that twinkle as you move your head.
	vec3 cell = floor(world_pos * 60.0);
	float h = hash13(cell);
	vec3 to_cam = CAMERA_POSITION_WORLD - world_pos;
	float dist = length(to_cam);
	float tw = fract(h * 91.7 + dot(to_cam / dist, vec3(13.1, 7.7, 11.3)) * 1.5);
	float glint = (1.0 - 0.8 * packed) * step(0.986, h) * smoothstep(0.82, 1.0, tw) * (1.0 - smoothstep(3.0, 12.0, dist));
	EMISSION = vec3(glint * 1.6);
}
"
		};
		return new ShaderMaterial { Shader = shader };
	}
}
