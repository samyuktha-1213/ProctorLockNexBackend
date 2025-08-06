import os
import base64
import asyncio
import cv2
import numpy as np
from fastapi import APIRouter, WebSocket, WebSocketDisconnect
from bson import ObjectId
from motor.motor_asyncio import AsyncIOMotorClient
from functions import ProctoringAnalyzer
import logging

logging.basicConfig(level=logging.INFO)
logger = logging.getLogger(__name__)

websocket_router = APIRouter()

MONGO_URI = os.getenv("MONGO_URI")
client = AsyncIOMotorClient(MONGO_URI)
db = client["ProctorLockExamNext"]
users_collection = db["users"]

# Helper to validate user id
async def validate_user(user_id):
    try:
        user = await users_collection.find_one({"_id": ObjectId(user_id)})
        return user is not None
    except Exception:
        return False

@websocket_router.websocket("/ws/proctor/{user_id}")
async def proctor_route(websocket: WebSocket, user_id: str):
    # Validate user before accepting the connection
    logger.info(f"Received connection request for user: {user_id}")
    if not await validate_user(user_id):
        await websocket.close(code=4001)  # custom close code for invalid user
        return

    logger.info(f"User {user_id} validated, accepting connection")
    await websocket.accept()
    analyzer = ProctoringAnalyzer()
    
    # Initialize round-specific violation counts
    round_violation_counts = {
        "round_1": 0,
        "round_2": 0,
        "round_3": 0
    }

    try:
        while True:
            # Accept a frame: assume as JSON base64 string for "frame"
            data = await websocket.receive_json()
            logger.info(f"Received data from user {user_id}: {len(str(data))} chars")
            logger.info(f"Data keys: {list(data.keys()) if isinstance(data, dict) else 'Not a dict'}")
            
            frame_b64 = data.get("frame")
            current_round = data.get("round", "round_1")  # Default to round_1 if not specified
            
            if not frame_b64:
                logger.info(f"No frame data found in message for user {user_id}")
                continue
                
            logger.info(f"Processing frame for user {user_id}, round: {current_round}, frame size: {len(frame_b64)} chars")
            
            try:
                jpg_bytes = base64.b64decode(frame_b64)
                np_arr = np.frombuffer(jpg_bytes, np.uint8)
                frame = cv2.imdecode(np_arr, cv2.IMREAD_COLOR)
                if frame is None:
                    logger.error(f"Failed to decode frame for user {user_id}")
                    continue
                logger.info(f"Frame decoded successfully for user {user_id}, shape: {frame.shape}")
            except Exception as e:
                logger.error(f"Error decoding frame for user {user_id}: {e}")
                continue

            # Analyze frame
            analysis = analyzer.analyze_frame(frame)
            violation = analysis.get("violation")
            
            # Get current violation count for the specific round
            current_violation_count = round_violation_counts.get(current_round, 0)
            
            logger.info(f"Analysis result for user {user_id}, round {current_round}: violation={violation}, current count={current_violation_count}")
            
            if violation:
                # Increase violation count for the specific round
                round_violation_counts[current_round] += 1
                current_violation_count = round_violation_counts[current_round]
                
                # Update MongoDB with round-specific violation count
                update_field = f"violation_counts.{current_round}"
                await users_collection.update_one(
                    {"_id": ObjectId(user_id)},
                    {"$set": {update_field: current_violation_count}}
                )
                
                # Send violation message with round-specific count
                await websocket.send_json({
                    "violation": violation, 
                    "count": current_violation_count,
                    "round": current_round,
                    "total_violations": sum(round_violation_counts.values())
                })

                # Check if this round has reached the limit
                if current_violation_count >= 555:
                    await websocket.send_json({
                        "termination": f"Violation limit reached for {current_round}. Exam terminated.",
                        "round": current_round,
                        "count": current_violation_count
                    })
                    await websocket.close(code=4002)
                    break
            else:
                logger.info(f"No violation detected for user {user_id}, round {current_round}, count remains {current_violation_count}")
                await websocket.send_json({
                    "violation": None, 
                    "count": current_violation_count,
                    "round": current_round,
                    "total_violations": sum(round_violation_counts.values())
                })

    except WebSocketDisconnect:
        logger.info(f"WebSocket disconnected for user {user_id}")
        pass

    finally:
        logger.info(f"WebSocket connection closed for user {user_id}")
