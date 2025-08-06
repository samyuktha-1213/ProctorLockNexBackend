# ProctorLock Exam Next Backend

This is the combined backend for the ProctorLock Exam Next application, which includes APIs for aptitude, technical, and coding questions.

## Structure

```
backend/
├── main.py                 # Main FastAPI application
├── aptitude.py            # Aptitude questions router
├── technical.py           # Technical questions router
├── coding.py              # Coding questions router
├── model.py               # Pydantic models
├── local_judge.py         # Local code execution utility
├── get_random_questions.py # Utility to get random questions
├── import_questions.py    # Utility to import questions from JSON
├── Coding_questions.json  # Sample coding questions data
├── requirements.txt       # Python dependencies
└── README.md             # This file
```

## Features

### 1. Aptitude Questions API (`/aptitude/*`)

- Upload DOCX files with aptitude questions
- CRUD operations for aptitude questions
- Image handling with Supabase storage
- Random question selection

### 2. Technical Questions API (`/technical/*`)

- Upload DOCX files with technical questions
- CRUD operations for technical questions
- Image handling with Supabase storage
- Random question selection

### 3. Coding Questions API (`/coding/*`)

- CRUD operations for coding questions
- Code submission and evaluation using Judge0
- Test case management
- Support for multiple programming languages
- Random question selection

## Setup

1. Install dependencies:

```bash
pip install -r requirements.txt
```

2. Set up environment variables in a `.env` file:

```env
# MongoDB Connection String (use your cloud MongoDB connection)
MONGO_URI=mongodb+srv://username:password@cluster.mongodb.net/ProctorLockExamNext?retryWrites=true&w=majority

# Supabase Configuration (for aptitude and technical questions)
SUPABASE_URL=your_supabase_url
SUPABASE_ANON_KEY=your_supabase_anon_key

# Judge0 Configuration (for coding questions)
JUDGE0_URL=https://judge0-ce.p.rapidapi.com
RAPIDAPI_KEY=your_rapidapi_key
```

3. Start MongoDB server

4. Run the application:

```bash
uvicorn main:app --reload --host 0.0.0.0 --port 8000
```

## API Endpoints

### Root Endpoints

- `GET /` - API information
- `GET /health` - Health check

### Aptitude Questions

- `GET /aptitude/questions` - Get aptitude questions
- `GET /aptitude/all_questions` - Get all aptitude questions
- `GET /aptitude/questionsbyid/{id}` - Get specific aptitude question
- `POST /aptitude/upload_docx` - Upload DOCX file
- `POST /aptitude/upload_single_question` - Upload single question
- `PUT /aptitude/questionsbyid/{id}` - Update question
- `DELETE /aptitude/delete_all_questions` - Delete all questions
- `DELETE /aptitude/delete_single_question/{id}` - Delete specific question

### Technical Questions

- `GET /technical/questions` - Get technical questions
- `GET /technical/all_questions` - Get all technical questions
- `GET /technical/questionsbyid/{id}` - Get specific technical question
- `POST /technical/upload_docx` - Upload DOCX file
- `POST /technical/upload_single_question` - Upload single question
- `PUT /technical/questionsbyid/{id}` - Update question
- `DELETE /technical/delete_all_questions` - Delete all questions
- `DELETE /technical/delete_single_question/{id}` - Delete specific question

### Coding Questions

- `GET /coding/health` - Coding service health check
- `GET /coding/judge/status` - Judge0 status check
- `GET /coding/questions` - Get all coding questions
- `GET /coding/questions/random` - Get random coding questions
- `GET /coding/questions/{id}` - Get specific coding question
- `GET /coding/questions/{id}/sample-test-cases` - Get sample test cases
- `POST /coding/questions` - Create new coding question
- `PUT /coding/questions/{id}` - Update coding question
- `DELETE /coding/questions/{id}` - Delete coding question
- `DELETE /coding/questions` - Delete all coding questions
- `POST /coding/submissions/submit` - Submit code for evaluation
- `POST /coding/submissions/autosave` - Autosave code draft
- `GET /coding/submissions/{id}/result` - Get submission result
- `GET /coding/drafts/{id}` - Get saved draft

## Utilities

### Import Questions

```bash
python import_questions.py
```

This will import coding questions from `Coding_questions.json` into MongoDB.

### Get Random Questions

```bash
python get_random_questions.py
```

This utility helps you select random questions for testing.

### Local Judge

The `local_judge.py` file contains a local code execution utility that can be used as an alternative to Judge0.

## Database Collections

- `aptitude_questions` - Stores aptitude questions
- `technical_questions` - Stores technical questions
- `coding_questions` - Stores coding questions

## Supported Programming Languages

- Python
- Java
- JavaScript
- C
- C++

## Notes

- The coding questions API uses Judge0 for code execution
- Image uploads for aptitude and technical questions are handled by Supabase
- All APIs support CORS for frontend integration
- The backend uses MongoDB for data storage
