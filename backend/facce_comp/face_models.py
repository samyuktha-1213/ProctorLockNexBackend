from pydantic import BaseModel
from typing import Optional, Dict, Any
from datetime import datetime

# ============================================================================
# FACE COMPARISON MODELS
# ============================================================================

class FaceComparisonRequest(BaseModel):
    user_id: str
    model: str = "VGG-Face"
    detector: str = "opencv"
    similarity_threshold: float = 70.0


class FaceComparisonResult(BaseModel):
    is_match: bool
    similarity_percentage: float
    distance: float
    threshold: float
    custom_threshold: float
    model_used: str
    deepface_verified: bool


class FaceComparisonSettings(BaseModel):
    model: str
    detector: str
    similarity_threshold: float


class FaceComparisonResponse(BaseModel):
    user_id: str
    user_name: str
    user_email: str
    comparison_result: FaceComparisonResult
    settings: FaceComparisonSettings
    message: str


class FaceComparisonError(BaseModel):
    detail: str
    error_type: str
    timestamp: datetime


class UserInfo(BaseModel):
    user_id: str
    user_name: str
    user_email: str
    photo_url: str


class ImageProcessingResult(BaseModel):
    success: bool
    image_array: Optional[Any] = None
    error_message: Optional[str] = None


class DeepFaceComparisonConfig(BaseModel):
    model_name: str = "VGG-Face"
    detector_backend: str = "opencv"
    enforce_detection: bool = True
    similarity_threshold: float = 70.0 