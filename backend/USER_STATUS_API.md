# User Status API Documentation

## Overview

The User Status API provides comprehensive tracking of user progress through all rounds of the assessment process. It helps determine what users should do next based on their current completion status.

## Available Endpoints

### 1. Get Comprehensive User Status

**GET** `/user/status/{user_id}`

Returns detailed information about user's progress through all rounds and provides guidance on next steps.

**Parameters:**

- `user_id` (path): The user ID to get status for

**Response:**

```json
{
  "user_id": "string",
  "overall_status": "in_progress|completed|failed",
  "current_round": 1,
  "current_section": "aptitude|technical|coding|technical_interview|hr_interview",
  "next_action": "start_aptitude|complete_aptitude|start_technical|...",
  "progress_percentage": 25,
  "round_1": {
    "status": "pass|fail|in_progress",
    "aptitude": {
      "status": "not_started|ongoing|completed",
      "passed": true,
      "completed": true
    },
    "technical": {
      "status": "not_started|ongoing|completed",
      "passed": true,
      "completed": true
    },
    "coding": {
      "status": "not_started|ongoing|completed",
      "passed": true,
      "completed": true
    }
  },
  "round_2": {
    "assigned": true,
    "slot_id": "string",
    "slot_date": "2024-01-01",
    "slot_time": "10:00",
    "technical_interview": {
      "status": "not_started|ongoing|completed",
      "passed": true,
      "completed": true
    }
  },
  "round_3": {
    "hr_interview": {
      "status": "not_started|ongoing|completed",
      "passed": true,
      "score": 8.5,
      "completed": true
    }
  },
  "guidance": {
    "message": "User-friendly guidance message",
    "next_step": "Description of what to do next",
    "requirements": ["Requirement 1", "Requirement 2"]
  }
}
```

### 2. Get User Exam Status

**GET** `/user/exam-status/{user_id}`

Returns basic exam status information for Round 1 sections.

**Parameters:**

- `user_id` (path): The user ID to get exam status for

**Response:**

```json
{
  "user_id": "string",
  "exam_started": true,
  "current_section": 1,
  "round_1": {
    "aptitude": {
      "status": "ongoing",
      "passed": false
    },
    "technical": {
      "status": "not_started",
      "passed": false
    },
    "coding": {
      "status": "not_started",
      "passed": false
    }
  }
}
```

### 3. Get User Progress

**GET** `/user/progress/{user_id}`

Returns a simplified progress summary with percentage completion.

**Parameters:**

- `user_id` (path): The user ID to get progress for

**Response:**

```json
{
  "user_id": "string",
  "progress_percentage": 25,
  "current_round": 1,
  "current_section": "aptitude",
  "overall_status": "in_progress",
  "next_action": "start_aptitude",
  "guidance": {
    "message": "Welcome! Please start with the aptitude test...",
    "next_step": "Begin the aptitude test",
    "requirements": ["Valid user account", "Stable internet connection"]
  }
}
```

## Progress Flow

### Round 1 Flow

1. **Start Aptitude** → `next_action: "start_aptitude"`
2. **Complete Aptitude** → `next_action: "complete_aptitude"`
3. **If Passed** → `next_action: "start_technical"`
4. **Complete Technical** → `next_action: "complete_technical"`
5. **If Passed** → `next_action: "start_coding"`
6. **Complete Coding** → `next_action: "complete_coding"`
7. **If All Passed** → `next_action: "wait_for_round2_assignment"`

### Round 2 Flow

1. **Wait for Assignment** → `next_action: "wait_for_round2_assignment"`
2. **Start Technical Interview** → `next_action: "start_technical_interview"`
3. **Complete Technical Interview** → `next_action: "complete_technical_interview"`
4. **If Passed** → `next_action: "start_hr_interview"`

### Round 3 Flow

1. **Start HR Interview** → `next_action: "start_hr_interview"`
2. **Complete HR Interview** → `next_action: "complete_hr_interview"`
3. **If Passed** → `next_action: "process_completed"`

## Status Values

### Overall Status

- `in_progress`: User is still going through the assessment
- `completed`: User has successfully completed all rounds
- `failed`: User has failed and cannot proceed

### Section Status

- `not_started`: Section hasn't been started yet
- `ongoing`: Section is currently in progress
- `completed`: Section has been completed (pass or fail)

### Pass/Fail Status

- `pass`: User passed the section
- `fail`: User failed the section

## Next Actions

The system provides specific guidance based on the user's current status:

### Round 1 Actions

- `start_aptitude`: Begin aptitude test
- `complete_aptitude`: Submit aptitude answers
- `retake_aptitude`: Contact support to retake
- `start_technical`: Begin technical test
- `complete_technical`: Submit technical answers
- `retake_technical`: Contact support to retake
- `start_coding`: Begin coding test
- `complete_coding`: Submit coding solutions
- `retake_coding`: Contact support to retake

### Round 2 Actions

- `wait_for_round2_assignment`: Wait for slot assignment
- `start_technical_interview`: Begin technical interview
- `complete_technical_interview`: Submit interview answers
- `retake_technical_interview`: Contact support to retake

### Round 3 Actions

- `start_hr_interview`: Begin HR interview
- `complete_hr_interview`: Submit HR interview answers
- `retake_hr_interview`: Contact support to retake
- `process_completed`: Assessment completed successfully

## Error Handling

All endpoints return appropriate HTTP status codes:

- `200`: Success
- `403`: Unauthorized (user can only access their own status)
- `404`: User not found
- `500`: Internal server error

## Authentication

All endpoints require authentication via Bearer token. Users can only access their own status unless they are admin users.

## Example Usage

### Frontend Integration

```javascript
// Get user status
const response = await fetch("/user/status/123", {
  headers: {
    Authorization: "Bearer " + token,
  },
});
const status = await response.json();

// Display progress
console.log(`Progress: ${status.progress_percentage}%`);
console.log(`Next Step: ${status.guidance.next_step}`);

// Check if user can proceed to next section
if (status.next_action === "start_technical") {
  // Enable technical test button
}
```

### Backend Integration

```python
# Get comprehensive status
status_data = await auth_service.get_user_comprehensive_status(user_id)

# Check if user can proceed to Round 2
if status_data['round_1']['status'] == 'pass':
    # Assign Round 2 slot
    pass

# Get guidance for user
guidance_message = status_data['guidance']['message']
```

## Testing

Use the provided test script to verify functionality:

```bash
python test_user_status.py
```

This will test the status functionality with both sample and real user data from the database.
