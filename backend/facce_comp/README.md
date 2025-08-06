# Face Comparison API

This module provides face comparison functionality using DeepFace for the ProctorLockExamNext system.

## Structure

The face comparison module follows a modular architecture with separate files for different concerns:

### Files

- **`face_models.py`** - Pydantic models for request/response validation
- **`face_functions.py`** - Business logic and service functions
- **`face_routes.py`** - FastAPI route definitions
- **`main.py`** - Application entry point and configuration
- **`__init__.py`** - Package initialization and exports

## Models (`face_models.py`)

Contains Pydantic models for:

- `FaceComparisonRequest` - Request model for face comparison
- `FaceComparisonResult` - Result of face comparison
- `FaceComparisonSettings` - Configuration settings
- `FaceComparisonResponse` - Complete API response
- `UserInfo` - User information from database
- `DeepFaceComparisonConfig` - DeepFace configuration

## Functions (`face_functions.py`)

Contains the `FaceComparisonService` class with methods:

- `download_image_from_url()` - Download images from URLs
- `process_uploaded_image()` - Process uploaded image files
- `save_temp_image()` - Save images as temporary files
- `compare_faces_deepface()` - Core face comparison logic
- `get_user_info()` - Retrieve user data from MongoDB
- `validate_comparison_parameters()` - Validate input parameters
- `cleanup_temp_files()` - Clean up temporary files
- `generate_comparison_message()` - Generate user-friendly messages

## Routes (`face_routes.py`)

Contains FastAPI routes:

- `POST /face/compare-faces` - Main face comparison endpoint
- `GET /face/health` - Health check endpoint
- `GET /face/models` - Get available models and detectors

## Usage

### Running the Application

```bash
cd backend/facce_comp
pip install -r requirements.txt
python main.py
```

### API Endpoints

#### Compare Faces

```http
POST /face/compare-faces
Content-Type: multipart/form-data

user_id: "507f1f77bcf86cd799439011"
uploaded_image: [image file]
model: "VGG-Face"
detector: "opencv"
similarity_threshold: 80.0
```

#### Health Check

```http
GET /face/health
```

#### Available Models

```http
GET /face/models
```

## Configuration

The application uses the following configuration:

- **MongoDB URL**: `mongodb+srv://root:root@cluster0.p4blxwp.mongodb.net/?retryWrites=true&w=majority&appName=Cluster0`
- **Database**: `ProctorLockExamNext`
- **Collection**: `users`
- **Default Model**: `VGG-Face`
- **Default Detector**: `opencv`
- **Default Similarity Threshold**: `70.0%`

## Dependencies

- `fastapi` - Web framework
- `motor` - Async MongoDB driver
- `deepface` - Face recognition library
- `opencv-python` - Computer vision library
- `pillow` - Image processing
- `numpy` - Numerical computing
- `requests` - HTTP library
- `python-multipart` - Form data handling
- `uvicorn` - ASGI server

## Error Handling

The module includes comprehensive error handling for:

- Invalid image formats
- Missing user data
- Face detection failures
- Database connection issues
- Network timeouts

## Logging

All operations are logged with appropriate levels:

- `INFO` - Normal operations
- `ERROR` - Error conditions
- `WARNING` - Non-critical issues
