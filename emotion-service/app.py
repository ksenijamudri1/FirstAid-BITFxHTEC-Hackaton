import asyncio
import logging
import os
import subprocess
import tempfile
from pathlib import Path
from typing import Any

import imageio_ffmpeg
from fastapi import FastAPI, File, HTTPException, UploadFile
from funasr import AutoModel
from voice_metrics import extract_voice_metrics

MODEL_ID = os.getenv("EMOTION2VEC_MODEL", "iic/emotion2vec_plus_large")
MAX_AUDIO_BYTES = 2 * 1024 * 1024
SUPPORTED_LABELS = {
	"angry", "disgusted", "fearful", "happy", "neutral",
	"other", "sad", "surprised", "unknown",
}

app = FastAPI(title="MindCare emotion2vec+ inference", docs_url=None, redoc_url=None)
model: Any | None = None
inference_lock = asyncio.Lock()
logger = logging.getLogger(__name__)


@app.on_event("startup")
def load_model() -> None:
	global model
	model = AutoModel(model=MODEL_ID, device=os.getenv("EMOTION2VEC_DEVICE", "cpu"))


@app.get("/health")
def health() -> dict[str, str]:
	if model is None:
		raise HTTPException(status_code=503, detail="Emotion model is not loaded.")
	return {"status": "ok", "model": MODEL_ID}


def first_label(result: Any) -> str:
	if not isinstance(result, list) or not result or not isinstance(result[0], dict):
		raise ValueError("Unexpected emotion2vec result format.")

	output = result[0]
	labels = output.get("labels")
	if isinstance(labels, str):
		labels = [labels]
	if not isinstance(labels, list) or not labels:
		raise ValueError("Emotion2vec returned no labels.")

	scores = output.get("scores")
	if isinstance(scores, list) and len(scores) == len(labels):
		label = labels[max(range(len(scores)), key=lambda index: float(scores[index]))]
	else:
		label = labels[0]

	label = str(label).rsplit("/", 1)[-1].strip().lower()
	if not label:
		label = "unknown"
	if label not in SUPPORTED_LABELS:
		raise ValueError("Emotion2vec returned an unsupported label.")
	return label


def convert_audio(source_path: str, output_path: str) -> None:
	command = [
		imageio_ffmpeg.get_ffmpeg_exe(), "-nostdin", "-y", "-i", source_path,
		"-t", "12", "-ac", "1", "-ar", "16000", "-acodec", "pcm_s16le", output_path,
	]
	subprocess.run(command, check=True, stdout=subprocess.DEVNULL, stderr=subprocess.PIPE, timeout=30)


def infer(path: str) -> str:
	if model is None:
		raise RuntimeError("Emotion model is not loaded.")
	result = model.generate(input=path, granularity="utterance", extract_embedding=False)
	return first_label(result)


@app.post("/analyze")
async def analyze(audio: UploadFile = File(...)) -> dict[str, Any]:
	if not audio.content_type or not audio.content_type.startswith("audio/"):
		raise HTTPException(status_code=415, detail="An audio file is required.")

	contents = await audio.read(MAX_AUDIO_BYTES + 1)
	if not contents:
		raise HTTPException(status_code=400, detail="Audio file is empty.")
	if len(contents) > MAX_AUDIO_BYTES:
		raise HTTPException(status_code=413, detail="Audio clip exceeds 2 MB.")

	suffix = Path(audio.filename or "clip.webm").suffix.lower()
	if suffix not in {".wav", ".webm", ".ogg", ".mp3", ".m4a"}:
		suffix = ".webm"

	path = ""
	wav_path = ""
	try:
		with tempfile.NamedTemporaryFile(suffix=suffix, delete=False) as temp_audio:
			temp_audio.write(contents)
			path = temp_audio.name
		with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as temp_wav:
			wav_path = temp_wav.name

		await asyncio.to_thread(convert_audio, path, wav_path)
		voice_metrics = await asyncio.to_thread(extract_voice_metrics, wav_path)
		if not voice_metrics["speech_detected"]:
			return {"labels": [], "voice_metrics": voice_metrics}
		async with inference_lock:
			label = await asyncio.to_thread(infer, wav_path)
		return {"labels": [label], "voice_metrics": voice_metrics}
	except HTTPException:
		raise
	except Exception as exc:
		logger.exception("Emotion2vec inference failed.")
		raise HTTPException(status_code=502, detail="Emotion inference failed.") from exc
	finally:
		if path:
			Path(path).unlink(missing_ok=True)
		if wav_path:
			Path(wav_path).unlink(missing_ok=True)
