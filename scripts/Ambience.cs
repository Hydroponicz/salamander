using Godot;
using System.Collections.Generic;

namespace SnowDay;

/// <summary>
/// All audio is synthesised on the fly: soft wind, the scrape of the blade, footstep crunches,
/// landing thumps and a quiet music-box melody. No audio files needed.
/// </summary>
public partial class Ambience : Node
{
	const float Rate = 22050f;

	public bool MusicOn = true;

	AudioStreamGeneratorPlayback _playback;
	uint _seed = 0x9E3779B9u;
	double _time;

	// Wind
	float _brown, _windLp, _windLp2;
	// Scrape
	float _scrapeTarget, _scrape, _scrHpState, _scrBp;
	// One-shots
	float _crunchEnv, _crunchAmp, _crunchLp;
	float _thumpEnv, _thumpAmp, _thumpPhase, _thumpLp;
	float _whooshEnv, _whooshAmp, _whooshLp;

	// Music box
	struct Voice { public float Freq, Phase, Amp, Pan; }
	readonly List<Voice> _voices = new();
	readonly List<(double time, float freq, float amp)> _scheduled = new();
	double _nextNote = 2.0;
	int _lastNote = 4;
	static readonly float[] Scale =
	{
		293.66f, 329.63f, 369.99f, 440.00f, 493.88f,   // D E F# A B
		587.33f, 659.25f, 739.99f, 880.00f, 987.77f,
	};

	Vector2[] _buffer = new Vector2[0];
	float _fxGain = -1f, _musicGain = -1f;

	public override void _Ready()
	{
		var gen = new AudioStreamGenerator { MixRate = Rate, BufferLength = 0.12f };
		var player = new AudioStreamPlayer { Stream = gen, VolumeDb = -8f };
		AddChild(player);
		player.Play();
		_playback = player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
	}

	public void SetScrape(float intensity) => _scrapeTarget = Mathf.Clamp(intensity, 0f, 1f);

	public void PlayCrunch(float amount)
	{
		_crunchEnv = 1f;
		_crunchAmp = Mathf.Clamp(amount, 0.2f, 1.2f) * (0.85f + 0.3f * Rand01());
	}

	public void PlayThump(float amount)
	{
		_thumpEnv = 1f;
		_thumpAmp = Mathf.Max(_thumpAmp * _thumpEnv, amount);
		_thumpPhase = 0f;
	}

	public void PlayWhoosh(float amount)
	{
		_whooshEnv = 0.001f;
		_whooshAmp = amount;
	}

	/// <summary>A little rising arpeggio for finishing the job.</summary>
	public void PlayFanfare()
	{
		float[] notes = { 293.66f, 369.99f, 440f, 587.33f, 739.99f, 880f };
		for (int i = 0; i < notes.Length; i++)
			_scheduled.Add((_time + 0.05 + i * 0.16, notes[i], 0.11f));
		_scheduled.Add((_time + 1.1, 587.33f, 0.08f));
		_scheduled.Add((_time + 1.1, 739.99f, 0.08f));
		_scheduled.Add((_time + 1.1, 1174.66f, 0.06f));
	}

	public override void _Process(double delta)
	{
		if (_playback == null) return;
		int frames = _playback.GetFramesAvailable();
		if (frames <= 0) return;
		if (_buffer.Length != frames) _buffer = new Vector2[frames];

		const float dt = 1f / Rate;
		// Sliders are squared for a perceptual feel; glide toward them to avoid clicks.
		float fxTarget = Settings.Effects * Settings.Effects;
		float musicTarget = Settings.Music * Settings.Music;
		if (_fxGain < 0f) { _fxGain = fxTarget; _musicGain = musicTarget; }
		float crunchDecay = Mathf.Exp(-dt / 0.06f);
		float thumpDecay = Mathf.Exp(-dt / 0.12f);
		float voiceDecay = Mathf.Exp(-dt / 1.3f);

		for (int n = 0; n < frames; n++)
		{
			_time += dt;
			ScheduleMusic();
			float white = Rand01() * 2f - 1f;

			// Wind: brown noise, lowpassed, with slow gusts.
			_brown = (_brown + 0.02f * white) / 1.02f;
			float gust = 0.55f + 0.3f * Mathf.Sin((float)(_time * 0.13)) * Mathf.Sin((float)(_time * 0.071 + 1.3)) + 0.15f * Mathf.Sin((float)(_time * 0.43));
			_windLp += 0.06f * (_brown * 3f - _windLp);
			_windLp2 += 0.3f * (_windLp - _windLp2);
			float wind = _windLp2 * gust * 0.55f;

			// Scrape: grainy band-passed noise.
			_scrape += (_scrapeTarget - _scrape) * 0.0025f;
			float hp = white - _scrHpState;
			_scrHpState += 0.12f * (white - _scrHpState);
			_scrBp += 0.4f * (hp - _scrBp);
			float grain = 0.75f + 0.25f * Mathf.Sin((float)(_time * 37.0)) * Mathf.Sin((float)(_time * 11.0));
			float scrape = _scrBp * _scrape * grain * 0.33f;

			// Footstep crunch: crackly, short.
			float crunch = 0f;
			if (_crunchEnv > 0.001f)
			{
				float crackle = Rand01() < 0.35f ? white : white * 0.25f;
				_crunchLp += 0.45f * (crackle - _crunchLp);
				crunch = _crunchLp * _crunchEnv * _crunchAmp * 0.28f;
				_crunchEnv *= crunchDecay;
			}

			// Landing thump: low sine plus soft noise.
			float thump = 0f;
			if (_thumpEnv > 0.001f)
			{
				_thumpPhase += Mathf.Tau * (55f + 50f * _thumpEnv) * dt;
				_thumpLp += 0.08f * (white - _thumpLp);
				thump = (Mathf.Sin(_thumpPhase) * 0.6f + _thumpLp * 1.6f) * _thumpEnv * _thumpAmp * 0.32f;
				_thumpEnv *= thumpDecay;
			}

			// Whoosh: swelling then fading air.
			float whoosh = 0f;
			if (_whooshEnv > 0f)
			{
				_whooshEnv += dt * 6f;
				float e = _whooshEnv < 0.35f ? _whooshEnv / 0.35f : Mathf.Max(0f, 1f - (_whooshEnv - 0.35f) / 0.5f);
				if (_whooshEnv > 0.85f) _whooshEnv = 0f;
				_whooshLp += (0.05f + 0.15f * e) * (white - _whooshLp);
				whoosh = _whooshLp * e * _whooshAmp * 0.25f;
			}

			_fxGain += (fxTarget - _fxGain) * 0.001f;
			_musicGain += (musicTarget - _musicGain) * 0.001f;
			float mono = (wind + scrape + crunch + thump + whoosh) * _fxGain;
			float l = mono, r = mono;

			// Music box voices.
			for (int v = _voices.Count - 1; v >= 0; v--)
			{
				var voice = _voices[v];
				voice.Phase += Mathf.Tau * voice.Freq * dt;
				if (voice.Phase > Mathf.Tau * 64f) voice.Phase -= Mathf.Tau * 64f;
				float s = Mathf.Sin(voice.Phase) + 0.22f * Mathf.Sin(voice.Phase * 2f) + 0.08f * Mathf.Sin(voice.Phase * 4.01f);
				s *= voice.Amp * _musicGain;
				l += s * (1f - voice.Pan);
				r += s * voice.Pan;
				voice.Amp *= voiceDecay;
				if (voice.Amp < 0.0005f) _voices.RemoveAt(v);
				else _voices[v] = voice;
			}

			_buffer[n] = new Vector2(SoftClip(l), SoftClip(r));
		}
		_playback.PushBuffer(_buffer);
	}

	void ScheduleMusic()
	{
		for (int i = _scheduled.Count - 1; i >= 0; i--)
		{
			if (_scheduled[i].time > _time) continue;
			AddVoice(_scheduled[i].freq, _scheduled[i].amp);
			_scheduled.RemoveAt(i);
		}

		if (_time < _nextNote) return;
		if (!MusicOn) { _nextNote = _time + 1.0; return; }
		// Wander gently around the pentatonic scale.
		_lastNote = Mathf.Clamp(_lastNote + (int)(Rand01() * 5f) - 2, 0, Scale.Length - 1);
		AddVoice(Scale[_lastNote], 0.045f);
		if (Rand01() < 0.25f) AddVoice(Scale[Mathf.Max(0, _lastNote - 3)] * 0.5f, 0.03f);
		_nextNote = _time + (Rand01() < 0.7f ? 0.75 : 1.5) + Rand01() * 0.4;
		if (Rand01() < 0.08f) _nextNote += 4.0; // a breath between phrases
	}

	void AddVoice(float freq, float amp)
	{
		if (_voices.Count > 24) _voices.RemoveAt(0);
		_voices.Add(new Voice { Freq = freq, Phase = 0f, Amp = amp, Pan = 0.3f + 0.4f * Rand01() });
	}

	float Rand01()
	{
		_seed ^= _seed << 13;
		_seed ^= _seed >> 17;
		_seed ^= _seed << 5;
		return (_seed & 0xFFFFFF) / 16777216f;
	}

	static float SoftClip(float x) => x / (1f + Mathf.Abs(x));
}
