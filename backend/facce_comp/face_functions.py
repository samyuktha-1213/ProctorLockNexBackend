import cv2
import numpy as np
from PIL import Image
import io
import requests
import tempfile
import os
import logging
from typing import Optional, Dict, Any
from fastapi import HTTPException
from deepface import DeepFace
from motor.motor_asyncio import AsyncIOMotorClient
from bson import ObjectId
from face_models import (
    FaceComparisonResult, 
    UserInfo, 
    ImageProcessingResult,
    DeepFaceComparisonConfig
)

# Configure logging
logging.basicConfig(level=logging.INFO)
logger = logging.getLogger(__name__)

class FaceComparisonService:
    def __init__(self, mongo_uri: str):
        self.mongo_uri = mongo_uri
        self.client = AsyncIOMotorClient(mongo_uri)
        self.database = self.client.ProctorLockExamNext
        self.collection = self.database.users
    
    def download_image_from_url(self, image_url: str) -> np.ndarray:
        """Download and process image from URL"""
        try:
            # Download image from URL
            response = requests.get(image_url, timeout=30)
            response.raise_for_status()
            
            # Convert to PIL Image
            pil_image = Image.open(io.BytesIO(response.content))
            
            # Convert to RGB if not already
            if pil_image.mode != 'RGB':
                pil_image = pil_image.convert('RGB')
            
            # Convert to numpy array
            image_array = np.array(pil_image)
            
            return image_array
        except requests.exceptions.RequestException as e:
            logger.error(f"Error downloading image from URL: {e}")
            raise HTTPException(status_code=400, detail="Failed to download image from URL")
        except Exception as e:
            logger.error(f"Error processing downloaded image: {e}")
            raise HTTPException(status_code=400, detail="Invalid image format from URL")

    def process_uploaded_image(self, image_bytes: bytes) -> np.ndarray:
        """Process uploaded image bytes"""
        try:
            # Convert to PIL Image
            pil_image = Image.open(io.BytesIO(image_bytes))
            
            # Convert to RGB if not already
            if pil_image.mode != 'RGB':
                pil_image = pil_image.convert('RGB')
            
            # Convert to numpy array
            image_array = np.array(pil_image)
            
            return image_array
        except Exception as e:
            logger.error(f"Error processing uploaded image: {e}")
            raise HTTPException(status_code=400, detail="Invalid image file format")

    def save_temp_image(self, image_array: np.ndarray) -> str:
        """Save numpy array as temporary image file"""
        try:
            temp_file = tempfile.NamedTemporaryFile(delete=False, suffix='.jpg')
            pil_image = Image.fromarray(image_array.astype(np.uint8))
            pil_image.save(temp_file.name, 'JPEG')
            temp_file.close()
            return temp_file.name
        except Exception as e:
            logger.error(f"Error saving temporary image: {e}")
            raise HTTPException(status_code=500, detail="Error processing image")

    def compare_faces_deepface(
        self, 
        img1_path: str, 
        img2_path: str, 
        config: DeepFaceComparisonConfig
    ) -> FaceComparisonResult:
        """Compare faces using DeepFace with custom similarity threshold"""
        try:
            # Verify faces exist and compare
            result = DeepFace.verify(
                img1_path=img1_path,
                img2_path=img2_path,
                model_name=config.model_name,
                detector_backend=config.detector_backend,
                enforce_detection=config.enforce_detection
            )
            
            # Calculate similarity percentage (DeepFace returns distance, lower = more similar)
            distance = result["distance"]
            threshold = result["threshold"]
            
            # Convert distance to similarity percentage (0-100%)
            # The calculation varies by model, but generally: similarity = (1 - distance) * 100
            if config.model_name in ['VGG-Face', 'Facenet', 'ArcFace']:
                # For these models, distance is typically 0-1, where 0 = identical
                similarity_percentage = max(0, (1 - distance) * 100)
            else:
                # For other models, use threshold-based calculation
                if distance <= threshold:
                    similarity_percentage = ((threshold - distance) / threshold) * 100
                else:
                    similarity_percentage = max(0, (1 - (distance / threshold)) * 50)
            
            # Apply custom threshold - only match if similarity > threshold
            is_match = similarity_percentage >= config.similarity_threshold
            
            return FaceComparisonResult(
                is_match=bool(is_match),
                similarity_percentage=round(float(similarity_percentage), 2),
                distance=round(float(distance), 4),
                threshold=round(float(threshold), 4),
                custom_threshold=config.similarity_threshold,
                model_used=config.model_name,
                deepface_verified=bool(result["verified"])  # Original DeepFace result
            )
        except ValueError as e:
            if "Face could not be detected" in str(e):
                raise HTTPException(status_code=400, detail="No face detected in one or both images")
            else:
                logger.error(f"DeepFace verification error: {e}")
                raise HTTPException(status_code=400, detail=f"Face verification failed: {str(e)}")
        except Exception as e:
            logger.error(f"DeepFace comparison error: {e}")
            raise HTTPException(status_code=500, detail="Face comparison failed")

    async def get_user_info(self, user_id: str) -> UserInfo:
        """Get user information from MongoDB"""
        try:
            # Convert string ID to ObjectId
            object_id = ObjectId(user_id)
            
            # Get user from MongoDB
            user_doc = await self.collection.find_one({"_id": object_id})
            if not user_doc:
                raise HTTPException(status_code=404, detail="User not found")
            
            # Get user's photo URL from database
            if "photo_url" not in user_doc or not user_doc["photo_url"]:
                raise HTTPException(status_code=404, detail="User photo URL not found in database")
            
            return UserInfo(
                user_id=user_id,
                user_name=user_doc.get("name", "Unknown"),
                user_email=user_doc.get("email", ""),
                photo_url=user_doc["photo_url"]
            )
        except Exception as e:
            logger.error(f"Error getting user info: {e}")
            raise HTTPException(status_code=500, detail="Error retrieving user information")

    def validate_comparison_parameters(
        self, 
        model: str, 
        detector: str, 
        similarity_threshold: float
    ) -> Dict[str, Any]:
        """Validate and normalize comparison parameters"""
        # Validate similarity threshold
        if not 0.0 <= similarity_threshold <= 100.0:
            similarity_threshold = 70.0
        
        # Validate model and detector choices
        valid_models = ['VGG-Face', 'Facenet', 'OpenFace', 'DeepFace', 'DeepID', 'ArcFace', 'Dlib']
        valid_detectors = ['opencv', 'ssd', 'dlib', 'mtcnn', 'retinaface']
        
        if model not in valid_models:
            model = 'VGG-Face'
        if detector not in valid_detectors:
            detector = 'opencv'
        
        return {
            "model": model,
            "detector": detector,
            "similarity_threshold": similarity_threshold
        }

    def cleanup_temp_files(self, temp_files: list) -> None:
        """Clean up temporary files"""
        for temp_file in temp_files:
            try:
                if os.path.exists(temp_file):
                    os.unlink(temp_file)
            except Exception as e:
                logger.warning(f"Failed to delete temporary file {temp_file}: {e}")

    def generate_comparison_message(
        self, 
        is_match: bool, 
        similarity_percentage: float, 
        threshold: float
    ) -> str:
        """Generate user-friendly comparison message"""
        if is_match:
            return f"Same person detected - {similarity_percentage}% similarity"
        else:
            return f"Different person detected - {similarity_percentage}% similarity (below {threshold}% threshold)" 