from fastapi import FastAPI, HTTPException, UploadFile, File, Form
from fastapi.middleware.cors import CORSMiddleware
import sounddevice as sd
import numpy as np
import io
from pydub import AudioSegment
import os

app = FastAPI(title="Voice Check Test Endpoint", version="1.0.0")

# Add CORS middleware
app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

# Target range for normal speech in quiet environments (in dB)
# Normal speech is typically between -30 to -10 dB
MIN_DB = -45  # Very soft speech
MAX_DB = -15  # Loud speech

def get_volume_db(audio_data):
    """Calculate volume in dB from audio data"""
    rms = np.sqrt(np.mean(np.square(audio_data)))
    db = 20 * np.log10(rms + 1e-6)  # dB scale
    return db

def evaluate_volume(db_level):
    """Evaluate volume and return appropriate message and status"""
    if db_level < MIN_DB:
        return {
            "message": "📢 You're speaking too softly. Please speak a bit louder so we can hear you clearly.",
            "status": "too_soft"
        }
    elif db_level > MAX_DB:
        return {
            "message": "🔇 You're speaking too loudly. Please lower your voice to a normal speaking level.",
            "status": "too_loud"
        }
    else:
        return {
            "message": "✅ Perfect! Your voice volume is clear and suitable for the interview.",
            "status": "perfect"
        }

def process_audio_file(audio_content):
    """Process uploaded audio file and convert to numpy array"""
    try:
        # For MP3 files
        with io.BytesIO(audio_content) as audio_io:
            audio = AudioSegment.from_mp3(audio_io)
            # Convert to mono if stereo
            if audio.channels > 1:
                audio = audio.set_channels(1)
            # Convert to numpy array
            audio_data = np.array(audio.get_array_of_samples(), dtype=np.float64)
            # Normalize
            audio_data = audio_data / (2**15)  # Normalize 16-bit audio
        return audio_data
    except Exception as e:
        raise ValueError("Invalid audio file format")

def validate_audio_file(filename):
    """Validate if the uploaded file is a supported audio format"""
    supported_formats = ('.wav', '.mp3', '.m4a', '.flac')
    if not filename.lower().endswith(supported_formats):
        raise ValueError("Only audio files are allowed")
    return True

@app.post("/voice-checking/check-voice-file")
async def check_voice_from_upload(
    user_id: str = Form(...),
    audio_file: UploadFile = File(...)
):
    """
    Check voice volume from uploaded audio file
    """
    try:
        # Validate file type
        validate_audio_file(audio_file.filename)
        
        # Read audio file
        audio_content = await audio_file.read()
        
        # Process audio file
        audio_data = process_audio_file(audio_content)
        
        # Calculate volume
        db_level = get_volume_db(audio_data)
        
        # Evaluate volume
        evaluation = evaluate_volume(db_level)
        
        return {
            "user_id": user_id,
            "volume_db": round(db_level, 2),
            "message": evaluation["message"],
            "status": evaluation["status"]
        }
        
    except ValueError as e:
        raise HTTPException(status_code=400, detail=str(e))
    except Exception as e:
        raise HTTPException(status_code=500, detail=f"Error processing voice check: {str(e)}")

@app.get("/voice-checking/status")
async def get_voice_check_status():
    """
    Get voice checking system status
    """
    return {
        "status": "active",
        "min_db": MIN_DB,
        "max_db": MAX_DB,
        "description": "Voice volume checking system for exam environment"
    }

@app.get("/")
def read_root():
    return {"message": "Voice Check Test Endpoint is running"}

if __name__ == "__main__":
    import uvicorn
    uvicorn.run(app, host="127.0.0.1", port=5000) 