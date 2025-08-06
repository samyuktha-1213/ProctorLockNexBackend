from fastapi import APIRouter, File, UploadFile, HTTPException, Form, Depends
from motor.motor_asyncio import AsyncIOMotorClient
import logging
from typing import Optional
from face_models import (
    FaceComparisonResponse, 
    FaceComparisonSettings,
    DeepFaceComparisonConfig
)
from face_functions import FaceComparisonService
from dotenv import load_dotenv
import os

# Configure logging
logging.basicConfig(level=logging.INFO)
logger = logging.getLogger(__name__)

load_dotenv()

MONGO_URI = os.getenv("MONGO_URI")

# Face comparison service instance
face_service = FaceComparisonService(MONGO_URI)

# Router
face_router = APIRouter(prefix="/face", tags=["Face Comparison"])

# ============================================================================
# FACE COMPARISON ROUTES
# ============================================================================

@face_router.post("/compare-faces", response_model=FaceComparisonResponse, tags=["Face Comparison - Main"])
async def compare_faces_route(
    user_id: str = Form(..., description="ObjectId of the user in MongoDB (as string)"),
    uploaded_image: UploadFile = File(..., description="Image file to compare"),
    model: str = Form("VGG-Face", description="Face recognition model (VGG-Face, Facenet, OpenFace, DeepFace, DeepID, ArcFace, Dlib)"),
    detector: str = Form("opencv", description="Face detector backend (opencv, ssd, dlib, mtcnn, retinaface)"),
    similarity_threshold: float = Form(70.0, description="Minimum similarity percentage for match (default: 70.0)")
):
    """
    Compare uploaded image with user's photo from MongoDB using DeepFace
    
    **Parameters:**
    - `user_id`: ObjectId of the user in MongoDB (as string)
    - `uploaded_image`: Image file to compare
    - `model`: Face recognition model (VGG-Face, Facenet, OpenFace, DeepFace, DeepID, ArcFace, Dlib)
    - `detector`: Face detector backend (opencv, ssd, dlib, mtcnn, retinaface)
    - `similarity_threshold`: Minimum similarity percentage for match (default: 70.0)
    
    **Example Request:**
    ```
    POST /face/compare-faces
    Content-Type: multipart/form-data
    
    user_id: "507f1f77bcf86cd799439011"
    uploaded_image: [image file]
    model: "VGG-Face"
    detector: "opencv"
    similarity_threshold: 80.0
    ```
    
    **Example Response:**
    ```json
    {
        "user_id": "507f1f77bcf86cd799439011",
        "user_name": "John Doe",
        "user_email": "john@example.com",
        "comparison_result": {
            "is_match": true,
            "similarity_percentage": 85.5,
            "distance": 0.145,
            "threshold": 0.25,
            "custom_threshold": 80.0,
            "model_used": "VGG-Face",
            "deepface_verified": true
        },
        "settings": {
            "model": "VGG-Face",
            "detector": "opencv",
            "similarity_threshold": 80.0
        },
        "message": "Same person detected - 85.5% similarity"
    }
    ```
    """
    temp_files = []
    
    try:
        # Validate uploaded file
        if not uploaded_image.content_type.startswith('image/'):
            raise HTTPException(status_code=400, detail="Uploaded file must be an image")
        
        # Validate and normalize parameters
        validated_params = face_service.validate_comparison_parameters(
            model, detector, similarity_threshold
        )
        
        # Get user information from database
        user_info = await face_service.get_user_info(user_id)
        logger.info(f"Processing images for user: {user_info.user_name} (ID: {user_id})")
        
        # Process both images
        # Download and save database image as temporary file
        db_image = face_service.download_image_from_url(user_info.photo_url)
        db_temp_path = face_service.save_temp_image(db_image)
        temp_files.append(db_temp_path)
        
        # Process and save uploaded image as temporary file
        uploaded_image_bytes = uploaded_image.file.read()
        uploaded_image_array = face_service.process_uploaded_image(uploaded_image_bytes)
        uploaded_temp_path = face_service.save_temp_image(uploaded_image_array)
        temp_files.append(uploaded_temp_path)
        
        # Create DeepFace configuration
        config = DeepFaceComparisonConfig(
            model_name=validated_params["model"],
            detector_backend=validated_params["detector"],
            similarity_threshold=validated_params["similarity_threshold"]
        )
        
        # Compare faces using DeepFace with custom threshold
        logger.info(f"Comparing faces using DeepFace with {validated_params['similarity_threshold']}% threshold...")
        comparison_result = face_service.compare_faces_deepface(
            db_temp_path, 
            uploaded_temp_path, 
            config
        )
        
        # Generate user-friendly message
        message = face_service.generate_comparison_message(
            comparison_result.is_match,
            comparison_result.similarity_percentage,
            validated_params["similarity_threshold"]
        )
        
        # Create settings object
        settings = FaceComparisonSettings(
            model=validated_params["model"],
            detector=validated_params["detector"],
            similarity_threshold=validated_params["similarity_threshold"]
        )
        
        # Prepare response
        response = FaceComparisonResponse(
            user_id=user_id,
            user_name=user_info.user_name,
            user_email=user_info.user_email,
            comparison_result=comparison_result,
            settings=settings,
            message=message
        )
        
        logger.info(f"Comparison completed for user {user_info.user_name}: {comparison_result.is_match} ({comparison_result.similarity_percentage}%)")
        return response
        
    except HTTPException:
        raise
    except Exception as e:
        logger.error(f"Unexpected error in face comparison: {e}")
        raise HTTPException(status_code=500, detail="Internal server error during face comparison")
    finally:
        # Clean up temporary files
        face_service.cleanup_temp_files(temp_files)


@face_router.get("/health", tags=["Face Comparison - System"])
async def face_health_check():
    """
    Health check endpoint for face comparison service
    
    **Example Response:**
    ```json
    {
        "status": "healthy",
        "service": "face-comparison",
        "database": "connected",
        "timestamp": "2024-01-01T12:00:00Z"
    }
    ```
    """
    try:
        # Test database connection
        await face_service.client.admin.command('ping')
        return {
            "status": "healthy",
            "service": "face-comparison",
            "database": "connected",
            "timestamp": "2024-01-01T12:00:00Z"
        }
    except Exception as e:
        logger.error(f"Health check failed: {e}")
        raise HTTPException(status_code=503, detail="Service unhealthy")


@face_router.get("/models", tags=["Face Comparison - Configuration"])
async def get_available_models():
    """
    Get available face recognition models and detectors
    
    **Example Response:**
    ```json
    {
        "models": [
            "VGG-Face",
            "Facenet", 
            "OpenFace",
            "DeepFace",
            "DeepID",
            "ArcFace",
            "Dlib"
        ],
        "detectors": [
            "opencv",
            "ssd",
            "dlib", 
            "mtcnn",
            "retinaface"
        ]
    }
    ```
    """
    return {
        "models": ['VGG-Face', 'Facenet', 'OpenFace', 'DeepFace', 'DeepID', 'ArcFace', 'Dlib'],
        "detectors": ['opencv', 'ssd', 'dlib', 'mtcnn', 'retinaface']
    } 