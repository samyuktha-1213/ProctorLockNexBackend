from fastapi import FastAPI
from fastapi import APIRouter
from pymongo import MongoClient
import motor.motor_asyncio
from dotenv import load_dotenv
import os
from fastapi import HTTPException
from fastapi import Path
from model import AptitudeQuestionModel
from bson import ObjectId
from fastapi import Body
from fastapi import UploadFile, File
from docx import Document
import tempfile
import uuid
import aiohttp
from zipfile import ZipFile
import random
import math



load_dotenv()

MONGO_URI = os.getenv("MONGO_URI")

client = motor.motor_asyncio.AsyncIOMotorClient(MONGO_URI)
db = client["ProctorLockExamNext"]
collection = db["aptitude_questions"]

aptitude = APIRouter()

# Supabase setup
SUPABASE_URL = os.getenv("SUPABASE_URL")
SUPABASE_ANON_KEY = os.getenv("SUPABASE_ANON_KEY")
SUPABASE_BUCKET = "aptitude-questions"

async def upload_image_to_supabase(filename, image_bytes):
    storage_url = f"{SUPABASE_URL}/storage/v1/object/{SUPABASE_BUCKET}/{filename}"
    headers = {
        "Authorization": f"Bearer {SUPABASE_ANON_KEY}",
        "apikey": SUPABASE_ANON_KEY,
        "Content-Type": "application/octet-stream"
    }
    async with aiohttp.ClientSession() as session:
        async with session.put(storage_url, data=image_bytes, headers=headers) as resp:
            if resp.status not in [200, 201]:
                raise Exception(f"Failed to upload image: {await resp.text()}")
    return f"{SUPABASE_URL}/storage/v1/object/public/{SUPABASE_BUCKET}/{filename}"

def has_images_in_paragraph(para):
    """More robust image detection"""
    try:
        # Check for various image elements
        for run in para.runs:
            if run._element.xpath('.//w:drawing'):
                return True
            if run._element.xpath('.//w:pict'):
                return True
            if run._element.xpath('.//w:object'):
                return True
            if run._element.xpath('.//w:blip'):
                return True
        return False
    except:
        return False

async def parse_docx_and_upload_images(docx_path):
    doc = Document(docx_path)
    zipf = ZipFile(docx_path)

    # Extract image binaries 
    image_files = [f for f in zipf.namelist() if f.startswith("word/media/")]
    image_files.sort()  # Ensure order is consistent
    image_data_list = [zipf.read(f) for f in image_files]
    
    # Track current image index for each question (resets per question)
    image_index = 0

    questions = []
    current_question = None
    current_options = {}
    current_answer = None
    current_main_topic = None
    current_sub_topic = None
    current_context = None  # 'question' or 'option'
    last_option_letter = None

    debug_logs = []  # For debugging
    
    for para in doc.paragraphs:
        text = para.text.strip()
        has_images = has_images_in_paragraph(para)
        
        debug_logs.append(f"Processing: '{text}' | Has images: {has_images} | Context: {current_context}")

        # Don't reset context too aggressively - preserve it for image assignment
        # Only reset context when we hit ANSWER, main topic, or subtopic
        if text.startswith(("ANSWER", "Main Topic", "main topic", "Subtopic", "subtopic")):
            current_context = None

        if text.startswith("Q"):
            debug_logs.append(f"Starting new question: '{text}' | Questions so far: {len(questions)}")
            
            # Save previous question if exists
            if current_question:
                debug_logs.append(f"Saving previous question: {current_question['text'][:50]}...")
                questions.append({
                    "question": current_question["text"],
                    "question_img": current_question.get("question_img"),
                    "correct_answer": current_answer or "",
                    "main_topic": current_main_topic or "",
                    "sub_topic": current_sub_topic or "",
                    "options": current_options
                })
                current_options = {}
                current_answer = None
                current_main_topic = None
                current_sub_topic = None

            # Reset image index for new question to allow image reuse across questions
            image_index = 0
            debug_logs.append(f"Reset image index to 0 for new question | Available images: {len(image_data_list)}")

            # Extract question text
            question_text = text.split(".", 1)[1].strip() if "." in text else text
            current_question = {"text": question_text, "question_img": None}
            current_context = "question"
            debug_logs.append(f"New question text: '{question_text}' | Context set to: {current_context}")

            # Handle images in question paragraph
            if has_images and image_index < len(image_data_list):
                filename = f"{uuid.uuid4()}.png"
                supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                current_question["question_img"] = supa_url
                image_index += 1

        elif text.startswith(("A.", "B.", "C.", "D.")):
            option_letter = text[0]  # Get A, B, C, or D
            option_text = text[2:].strip()
            current_options[option_letter] = {"text": option_text, "img_url": None}
            last_option_letter = option_letter
            current_context = "option"

            # Handle images in option paragraph
            if has_images and image_index < len(image_data_list):
                filename = f"{uuid.uuid4()}.png"
                supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                current_options[option_letter]["img_url"] = supa_url
                image_index += 1

        elif text.startswith("ANSWER"):
            current_answer = text.split(":")[-1].strip()
            current_context = None

        elif text.lower().startswith("main topic"):
            current_main_topic = text.split(":")[-1].strip()
            current_context = None

        elif text.lower().startswith("subtopic"):
            current_sub_topic = text.split(":")[-1].strip()
            current_context = None

        # Handle standalone images (paragraphs with only images, no text)
        elif not text and has_images:
            debug_logs.append(f"Found image paragraph | Context: {current_context} | Last option: {last_option_letter} | Image index: {image_index}/{len(image_data_list)}")
            
            if image_index < len(image_data_list):
                filename = f"{uuid.uuid4()}.png"
                supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                image_index += 1
                
                debug_logs.append(f"Uploading image: {supa_url} | Context: {current_context} | Last option: {last_option_letter}")

                # Priority assignment logic
                assigned = False
                
                # 1. If we're in question context and question doesn't have image
                if current_context == "question" and current_question and not current_question.get("question_img"):
                    current_question["question_img"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to question: {supa_url}")
                
                # 2. If we're in option context and last option doesn't have image
                elif current_context == "option" and last_option_letter and current_options.get(last_option_letter) and not current_options[last_option_letter].get("img_url"):
                    current_options[last_option_letter]["img_url"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to option {last_option_letter}: {supa_url}")
                
                # 3. Fallback: Try to assign to last option if it doesn't have image
                elif last_option_letter and current_options.get(last_option_letter) and not current_options[last_option_letter].get("img_url"):
                    current_options[last_option_letter]["img_url"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to last option {last_option_letter} (fallback): {supa_url}")
                
                # 4. Final fallback: assign to current question if no image
                elif current_question and not current_question.get("question_img"):
                    current_question["question_img"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to current question (fallback): {supa_url}")
                
                if not assigned:
                    debug_logs.append(f"WARNING: Could not assign image: {supa_url}")
            else:
                debug_logs.append(f"WARNING: Image detected but no more images available in data list")

    # Save the last question if it exists
    if current_question:
        debug_logs.append(f"Saving final question: {current_question['text'][:50]}...")
        questions.append({
            "question": current_question["text"],
            "question_img": current_question.get("question_img"),
            "correct_answer": current_answer or "",
            "main_topic": current_main_topic or "",
            "sub_topic": current_sub_topic or "",
            "options": current_options
        })
    
    debug_logs.append(f"Total questions processed: {len(questions)}")

    # Process any remaining unassigned images (shouldn't happen with well-formed docs)
    while image_index < len(image_data_list):
        filename = f"{uuid.uuid4()}.png"
        supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
        image_index += 1
        print(f"Warning: Unassigned image found: {supa_url}")

    # Print debug logs for troubleshooting
    for log in debug_logs:
        print(log)
    
    return questions
# GET routes
@aptitude.get("/aptitude/all_questions", response_model=list[AptitudeQuestionModel])
async def get_all_aptitude_questions():
    questions = []
    async for q in collection.find():
        q.pop('_id', None)
        # Handle None values for validation
        q['main_topic'] = q.get('main_topic') or ""
        q['sub_topic'] = q.get('sub_topic') or ""
        q['correct_answer'] = q.get('correct_answer') or ""
        questions.append(q)
    return questions

@aptitude.get("/aptitude/questionsbyid/{mongo_id}", response_model=AptitudeQuestionModel)
async def get_single_question(mongo_id: str = Path(..., description="The MongoDB ObjectId of the question to retrieve")):
    q = await collection.find_one({"_id": ObjectId(mongo_id)})
    if not q:
        raise HTTPException(status_code=404, detail="Question not found")
    q.pop('_id', None)
    # Handle None values for validation
    q['main_topic'] = q.get('main_topic') or ""
    q['sub_topic'] = q.get('sub_topic') or ""
    q['correct_answer'] = q.get('correct_answer') or ""
    return q

@aptitude.get("/aptitude/questions", response_model=list[AptitudeQuestionModel])
async def get_aptitude_questions():
    """
    Get 25 questions with equal distribution across main topics and subtopics.
    Questions are randomly selected within each category.
    """
    try:
        # Get all distinct main topics
        main_topics = await collection.distinct("main_topic")
        main_topics = [topic for topic in main_topics if topic and topic.strip()]
        
        if not main_topics:
            raise HTTPException(status_code=404, detail="No main topics found")
        
        total_questions = 25
        questions_per_main_topic = total_questions // len(main_topics)
        extra_questions = total_questions % len(main_topics)
        
        all_selected_questions = []
        
        # Process each main topic
        for i, main_topic in enumerate(main_topics):
            # Calculate questions for this main topic (distribute extra questions to first few topics)
            current_topic_questions = questions_per_main_topic + (1 if i < extra_questions else 0)
            
            # Get all distinct subtopics for this main topic
            subtopics = await collection.distinct("sub_topic", {"main_topic": main_topic})
            subtopics = [subtopic for subtopic in subtopics if subtopic and subtopic.strip()]
            
            if not subtopics:
                # If no subtopics, get random questions from this main topic
                pipeline = [
                    {"$match": {"main_topic": main_topic}},
                    {"$sample": {"size": current_topic_questions}}
                ]
                async for q in collection.aggregate(pipeline):
                    q.pop('_id', None)
                    q['main_topic'] = q.get('main_topic') or ""
                    q['sub_topic'] = q.get('sub_topic') or ""
                    q['correct_answer'] = q.get('correct_answer') or ""
                    all_selected_questions.append(q)
                continue
            
            # Calculate questions per subtopic
            questions_per_subtopic = current_topic_questions // len(subtopics)
            extra_subtopic_questions = current_topic_questions % len(subtopics)
            
            # If we have more subtopics than questions needed, randomly select subtopics
            if len(subtopics) > current_topic_questions:
                selected_subtopics = random.sample(subtopics, current_topic_questions)
                questions_per_subtopic = 1
                extra_subtopic_questions = 0
            else:
                selected_subtopics = subtopics
            
            # Get questions from each selected subtopic
            for j, subtopic in enumerate(selected_subtopics):
                # Calculate questions for this subtopic
                current_subtopic_questions = questions_per_subtopic + (1 if j < extra_subtopic_questions else 0)
                
                if current_subtopic_questions > 0:
                    # Get random questions from this subtopic
                    pipeline = [
                        {"$match": {"main_topic": main_topic, "sub_topic": subtopic}},
                        {"$sample": {"size": current_subtopic_questions}}
                    ]
                    async for q in collection.aggregate(pipeline):
                        q.pop('_id', None)
                        q['main_topic'] = q.get('main_topic') or ""
                        q['sub_topic'] = q.get('sub_topic') or ""
                        q['correct_answer'] = q.get('correct_answer') or ""
                        all_selected_questions.append(q)
        
        # Shuffle the final list to randomize the order
        random.shuffle(all_selected_questions)
        
        # Ensure we have exactly 25 questions (trim if necessary)
        return all_selected_questions[:25]
        
    except Exception as e:
        raise HTTPException(status_code=500, detail=f"Error fetching balanced questions: {str(e)}")

# POST routes
@aptitude.post("/aptitude/upload_docx")
async def upload_docx(file: UploadFile = File(...)):
    if not file.filename or not file.filename.endswith(".docx"):
        raise HTTPException(status_code=400, detail="Only .docx files are supported.")
    
    # Save the uploaded .docx temporarily
    with tempfile.NamedTemporaryFile(delete=False, suffix=".docx") as tmp:
        tmp.write(await file.read())
        tmp_path = tmp.name

    # Process the file
    questions = await parse_docx_and_upload_images(tmp_path)

    # Save each question to MongoDB
    inserted_ids = []
    for q in questions:
        result = await collection.insert_one(q)
        inserted_ids.append(str(result.inserted_id))

    os.remove(tmp_path)
    
    # Debug information
    debug_info = []
    for i, q in enumerate(questions, 1):
        debug_info.append({
            "question_number": i,
            "has_question_image": bool(q.get("question_img")),
            "question_img_url": q.get("question_img"),
            "options_with_images": {
                k: bool(v.get("img_url")) for k, v in q.get("options", {}).items()
            }
        })
    
    return {
        "message": "Questions uploaded successfully", 
        "inserted": len(inserted_ids), 
        "ids": inserted_ids,
        "debug_info": debug_info
    }

@aptitude.post("/aptitude/upload_single_question", response_model=AptitudeQuestionModel)
async def upload_single_question(question: dict = Body(...)):
    question.pop('_id', None)
    await collection.insert_one(question)
    return question

# PUT routes
@aptitude.put("/aptitude/questionsbyid/{mongo_id}", response_model=AptitudeQuestionModel)
async def update_single_question(mongo_id: str, update: dict):
    update = {k: v for k, v in update.items() if k != "_id"}
    result = await collection.find_one_and_update(
        {"_id": ObjectId(mongo_id)},
        {"$set": update},
        return_document=True
    )
    if not result:
        raise HTTPException(status_code=404, detail="Question not found")
    result.pop('_id', None)
    # Handle None values for validation
    result['main_topic'] = result.get('main_topic') or ""
    result['sub_topic'] = result.get('sub_topic') or ""
    result['correct_answer'] = result.get('correct_answer') or ""
    return result

# DELETE routes
@aptitude.delete("/aptitude/delete_all_questions")
async def delete_all_questions():
    # First, get all questions to extract image URLs
    questions = []
    async for q in collection.find():
        questions.append(q)
    
    # Extract all image URLs from questions
    image_urls = []
    for q in questions:
        # Question image
        if q.get('question_img'):
            image_urls.append(q['question_img'])
        
        # Option images
        options = q.get('options', {})
        for option_key, option_data in options.items():
            if isinstance(option_data, dict) and option_data.get('img_url'):
                image_urls.append(option_data['img_url'])
    
    # Delete images from Supabase
    deleted_images = 0
    for image_url in image_urls:
        try:
            # Extract filename from URL
            filename = image_url.split('/')[-1]
            delete_url = f"{SUPABASE_URL}/storage/v1/object/{SUPABASE_BUCKET}/{filename}"
            headers = {
                "Authorization": f"Bearer {SUPABASE_ANON_KEY}",
                "apikey": SUPABASE_ANON_KEY
            }
            
            async with aiohttp.ClientSession() as session:
                async with session.delete(delete_url, headers=headers) as resp:
                    if resp.status in [200, 204]:
                        deleted_images += 1
        except Exception as e:
            # Log error but continue with deletion
            print(f"Failed to delete image {image_url}: {e}")
    
    # Delete all questions from MongoDB
    result = await collection.delete_many({})
    
    return {
        "deleted_count": result.deleted_count,
        "deleted_images": deleted_images,
        "total_images_found": len(image_urls)
    }

@aptitude.delete("/aptitude/delete_single_question/{mongo_id}")
async def delete_single_question(mongo_id: str = Path(..., description="The MongoDB ObjectId of the question to delete")):
    # First, get the question to extract image URLs
    q = await collection.find_one({"_id": ObjectId(mongo_id)})
    if not q:
        raise HTTPException(status_code=404, detail="Question not found")
    
    # Extract image URLs from the question
    image_urls = []
    
    # Question image
    if q.get('question_img'):
        image_urls.append(q['question_img'])
    
    # Option images
    options = q.get('options', {})
    for option_key, option_data in options.items():
        if isinstance(option_data, dict) and option_data.get('img_url'):
            image_urls.append(option_data['img_url'])
    
    # Delete images from Supabase
    deleted_images = 0
    for image_url in image_urls:
        try:
            # Extract filename from URL
            filename = image_url.split('/')[-1]
            delete_url = f"{SUPABASE_URL}/storage/v1/object/{SUPABASE_BUCKET}/{filename}"
            headers = {
                "Authorization": f"Bearer {SUPABASE_ANON_KEY}",
                "apikey": SUPABASE_ANON_KEY
            }
            
            async with aiohttp.ClientSession() as session:
                async with session.delete(delete_url, headers=headers) as resp:
                    if resp.status in [200, 204]:
                        deleted_images += 1
        except Exception as e:
            # Log error but continue with deletion
            print(f"Failed to delete image {image_url}: {e}")
    
    # Delete the question from MongoDB
    result = await collection.delete_one({"_id": ObjectId(mongo_id)})
    
    return {
        "deleted": result.deleted_count > 0,
        "deleted_images": deleted_images,
        "total_images_found": len(image_urls)
    }


