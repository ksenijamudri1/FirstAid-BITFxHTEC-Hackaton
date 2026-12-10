import wave
from typing import Any

import numpy as np


def extract_voice_metrics(path: str) -> dict[str, Any]:
	with wave.open(path, "rb") as wav:
		if wav.getframerate() != 16000 or wav.getnchannels() != 1 or wav.getsampwidth() != 2:
			raise ValueError("Expected mono 16 kHz 16-bit PCM audio.")
		samples = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2").astype(np.float32) / 32768.0
		sample_rate = wav.getframerate()

	if samples.size == 0:
		return {
			"speech_detected": False,
			"duration_seconds": 0.0,
			"pitch_median_hz": None,
			"pitch_range_hz": None,
			"rms_dbfs": None,
			"speech_activity_percent": 0.0,
			"pause_count": 0,
			"pause_duration_seconds": 0.0,
		}

	frame_size = int(sample_rate * 0.04)
	hop_size = int(sample_rate * 0.02)
	starts = range(0, max(1, samples.size - frame_size + 1), hop_size)
	frames = [samples[start:start + frame_size] for start in starts]
	if not frames or frames[-1].size < frame_size:
		frames.append(samples[-frame_size:] if samples.size >= frame_size else np.pad(samples, (0, frame_size - samples.size)))

	rms_values = np.asarray([float(np.sqrt(np.mean(frame * frame))) for frame in frames])
	threshold = max(0.008, float(rms_values.max()) * 0.08)
	active = rms_values >= threshold
	active_rms = rms_values[active]
	rms_dbfs = float(20 * np.log10(max(float(np.sqrt(np.mean(active_rms ** 2))), 1e-8))) if active_rms.size else None

	window = np.hanning(frame_size).astype(np.float32)
	min_lag = int(sample_rate / 400)
	max_lag = int(sample_rate / 60)
	pitch_values = []
	for frame, is_active in zip(frames, active):
		if not is_active:
			continue
		centered = (frame - np.mean(frame)) * window
		if float(np.sqrt(np.mean(centered * centered))) < 0.006:
			continue
		correlation = np.correlate(centered, centered, mode="full")[frame_size - 1:]
		if correlation[0] <= 0:
			continue
		region = correlation[min_lag:max_lag + 1]
		lag = min_lag + int(np.argmax(region))
		if correlation[lag] / correlation[0] >= 0.55:
			pitch_values.append(sample_rate / lag)

	speech_detected = len(pitch_values) * hop_size / sample_rate >= 0.24
	pause_count = 0
	pause_duration = 0.0
	inactive = ~active
	start = 0
	while start < inactive.size:
		if not inactive[start]:
			start += 1
			continue
		end = start + 1
		while end < inactive.size and inactive[end]:
			end += 1
		duration = (end - start) * hop_size / sample_rate
		if start > 0 and end < inactive.size and duration >= 0.25:
			pause_count += 1
			pause_duration += duration
		start = end

	return {
		"speech_detected": speech_detected,
		"duration_seconds": samples.size / sample_rate,
		"pitch_median_hz": float(np.median(pitch_values)) if pitch_values else None,
		"pitch_range_hz": float(np.percentile(pitch_values, 95) - np.percentile(pitch_values, 5)) if len(pitch_values) >= 3 else None,
		"rms_dbfs": rms_dbfs,
		"speech_activity_percent": float(np.mean(active) * 100),
		"pause_count": pause_count,
		"pause_duration_seconds": pause_duration,
	}
