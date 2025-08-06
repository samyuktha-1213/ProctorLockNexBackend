#!/usr/bin/env python3
"""
Test script for user status functionality
This script demonstrates how to use the new user status routes
"""

import asyncio
import motor.motor_asyncio
import os
from dotenv import load_dotenv
from Auth.auth_service import AuthService

load_dotenv()

MONGO_URI = os.getenv("MONGO_URI")
client = motor.motor_asyncio.AsyncIOMotorClient(MONGO_URI)

# Initialize auth service
auth_service = AuthService(client)

async def test_user_status():
    """Test the user status functionality"""
    print("Testing User Status Functionality")
    print("=" * 50)
    
    # Test with a sample user ID (you'll need to replace this with a real user ID)
    test_user_id = "507f1f77bcf86cd799439011"  # Replace with actual user ID
    
    try:
        # Test comprehensive status
        print("\n1. Testing Comprehensive User Status:")
        status_data = await auth_service.get_user_comprehensive_status(test_user_id)
        
        if "error" in status_data:
            print(f"Error: {status_data['error']}")
        else:
            print(f"User ID: {status_data['user_id']}")
            print(f"Overall Status: {status_data['overall_status']}")
            print(f"Current Round: {status_data['current_round']}")
            print(f"Current Section: {status_data['current_section']}")
            print(f"Progress: {status_data['progress_percentage']}%")
            print(f"Next Action: {status_data['next_action']}")
            print(f"Guidance: {status_data['guidance']['message']}")
            print(f"Next Step: {status_data['guidance']['next_step']}")
            print(f"Requirements: {', '.join(status_data['guidance']['requirements'])}")
            
            # Print round details
            print("\nRound 1 Details:")
            round1 = status_data['round_1']
            print(f"  Overall Status: {round1['status']}")
            print(f"  Aptitude: {round1['aptitude']['status']} (Passed: {round1['aptitude']['passed']})")
            print(f"  Technical: {round1['technical']['status']} (Passed: {round1['technical']['passed']})")
            print(f"  Coding: {round1['coding']['status']} (Passed: {round1['coding']['passed']})")
            
            print("\nRound 2 Details:")
            round2 = status_data['round_2']
            print(f"  Assigned: {round2['assigned']}")
            if round2['assigned']:
                print(f"  Slot Date: {round2['slot_date']}")
                print(f"  Slot Time: {round2['slot_time']}")
            print(f"  Technical Interview: {round2['technical_interview']['status']} (Passed: {round2['technical_interview']['passed']})")
            
            print("\nRound 3 Details:")
            round3 = status_data['round_3']
            print(f"  HR Interview: {round3['hr_interview']['status']} (Passed: {round3['hr_interview']['passed']})")
            if round3['hr_interview']['score'] > 0:
                print(f"  HR Interview Score: {round3['hr_interview']['score']}")
        
        # Test exam status
        print("\n2. Testing Exam Status:")
        exam_status = await auth_service.get_user_exam_status(test_user_id)
        
        if "error" in exam_status:
            print(f"Error: {exam_status['error']}")
        else:
            print(f"Exam Started: {exam_status['exam_started']}")
            print(f"Current Section: {exam_status['current_section']}")
            
    except Exception as e:
        print(f"Error during testing: {e}")

async def test_with_real_user():
    """Test with a real user from the database"""
    print("\n" + "=" * 50)
    print("Testing with Real User from Database")
    print("=" * 50)
    
    try:
        # Get a real user from the database
        users_collection = client.ProctorLockExamNext.users
        user = await users_collection.find_one()
        
        if user:
            user_id = str(user["_id"])
            print(f"Testing with user: {user.get('email', 'Unknown')} (ID: {user_id})")
            
            status_data = await auth_service.get_user_comprehensive_status(user_id)
            
            if "error" not in status_data:
                print(f"Status: {status_data['overall_status']}")
                print(f"Progress: {status_data['progress_percentage']}%")
                print(f"Next Action: {status_data['next_action']}")
                print(f"Guidance: {status_data['guidance']['message']}")
            else:
                print(f"Error: {status_data['error']}")
        else:
            print("No users found in database")
            
    except Exception as e:
        print(f"Error testing with real user: {e}")

if __name__ == "__main__":
    # Run the tests
    asyncio.run(test_user_status())
    asyncio.run(test_with_real_user()) 