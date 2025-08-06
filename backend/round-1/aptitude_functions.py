import os
import uuid
import aiohttp
from docx import Document
from zipfile import ZipFile
from dotenv import load_dotenv

load_dotenv()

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
    # Track which images have been uploaded to Supabase (by filename) to prevent duplicates
    uploaded_filenames = set()

    questions = []
    current_question = None
    current_options = {}
    current_answer = None
    current_main_topic = None
    current_sub_topic = None
    current_context = None  # 'question' or 'option'
    last_option_letter = None
    last_processed_para_has_image = False  # Track if last paragraph had image
    uploaded_images_count = 0  # Track total uploaded images

    debug_logs = []  # For debugging
    question_number = 0  # Track question number for naming
    
    for para in doc.paragraphs:
        text = para.text.strip()
        has_images = has_images_in_paragraph(para)
        
        debug_logs.append(f"Processing: '{text}' | Has images: {has_images} | Context: {current_context} | Last processed had image: {last_processed_para_has_image} | Uploaded count: {uploaded_images_count} | Image index: {image_index}")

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
            last_processed_para_has_image = False  # Reset flag for new question
            debug_logs.append(f"Reset image index to 0 for new question | Available images: {len(image_data_list)}")

            # Extract question text
            question_text = text.split(".", 1)[1].strip() if "." in text else text
            current_question = {"text": question_text, "question_img": None}
            current_context = "question"
            debug_logs.append(f"New question text: '{question_text}' | Context set to: {current_context}")

            question_number += 1  # Increment question number for each new question

            # Handle images in question paragraph
            if has_images and image_index < len(image_data_list):
                filename = f"Q-{question_number}.png"
                if filename not in uploaded_filenames:
                    supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                    current_question["question_img"] = supa_url
                    uploaded_filenames.add(filename)
                    uploaded_images_count += 1
                    last_processed_para_has_image = True
                    debug_logs.append(f"Uploaded question image: {supa_url}")
                else:
                    debug_logs.append(f"WARNING: Image {filename} already uploaded, skipping")
                    last_processed_para_has_image = False
                image_index += 1
            elif has_images:
                if image_index >= len(image_data_list):
                    debug_logs.append(f"WARNING: No more images available for question {question_number}")
                last_processed_para_has_image = False
            else:
                last_processed_para_has_image = False
                debug_logs.append("No image uploaded for question")

        elif text.startswith(("A.", "B.", "C.", "D.")):
            option_letter = text[0]  # Get A, B, C, or D
            option_text = text[2:].strip()
            current_options[option_letter] = {"text": option_text, "img_url": None}
            last_option_letter = option_letter
            current_context = "option"

            # Handle images in option paragraph
            if has_images and image_index < len(image_data_list):
                filename = f"Q-{question_number}-op-{option_letter}.png"
                if filename not in uploaded_filenames:
                    supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                    current_options[option_letter]["img_url"] = supa_url
                    uploaded_filenames.add(filename)
                    uploaded_images_count += 1
                    last_processed_para_has_image = True
                    debug_logs.append(f"Uploaded image for option {option_letter}: {supa_url}")
                else:
                    debug_logs.append(f"WARNING: Image {filename} already uploaded, skipping")
                    last_processed_para_has_image = False
                image_index += 1
            elif has_images:
                if image_index >= len(image_data_list):
                    debug_logs.append(f"WARNING: No more images available for option {option_letter}")
                last_processed_para_has_image = False
            else:
                last_processed_para_has_image = False
                debug_logs.append(f"No image uploaded for option {option_letter}")


        elif text.startswith("ANSWER"):
            current_answer = text.split(":")[-1].strip()
            current_context = None
            last_processed_para_has_image = False

        elif text.lower().startswith("main topic"):
            current_main_topic = text.split(":")[-1].strip()
            current_context = None
            last_processed_para_has_image = False

        elif text.lower().startswith("subtopic"):
            current_sub_topic = text.split(":")[-1].strip()
            current_context = None
            last_processed_para_has_image = False

        # Handle standalone images (paragraphs with only images, no text)
        elif not text and has_images:
            debug_logs.append(f"Found image paragraph | Context: {current_context} | Last option: {last_option_letter} | Last processed had image: {last_processed_para_has_image} | Image index: {image_index}/{len(image_data_list)}")
            
            # Skip if the last processed paragraph already had an image (to avoid duplicates)
            if last_processed_para_has_image:
                debug_logs.append(f"SKIPPED: Last paragraph already had image, skipping duplicate")
                continue
            
            # Upload image if available and not already processed
            if image_index < len(image_data_list):
                # Use context to determine filename
                if current_context == "option" and last_option_letter:
                    filename = f"Q-{question_number}-op-{last_option_letter}.png"
                elif current_context == "question":
                    filename = f"Q-{question_number}.png"
                else:
                    filename = f"Q-{question_number}.png"
                
                if filename not in uploaded_filenames:
                    supa_url = await upload_image_to_supabase(filename, image_data_list[image_index])
                    uploaded_filenames.add(filename)
                    uploaded_images_count += 1
                    last_processed_para_has_image = True
                else:
                    debug_logs.append(f"WARNING: Image {filename} already uploaded, skipping")
                    last_processed_para_has_image = False
                image_index += 1
            elif has_images:
                if image_index >= len(image_data_list):
                    debug_logs.append(f"WARNING: No more images available for standalone image")
                continue
            
            # Priority assignment logic for uploaded standalone image
            if last_processed_para_has_image:
                debug_logs.append(f"Uploading standalone image: {supa_url} | Context: {current_context} | Last option: {last_option_letter}")

                # Priority assignment logic
                assigned = False
                
                # 1. If we're in option context and last option doesn't have image (highest priority for standalone images)

                if current_context == "option" and last_option_letter and current_options.get(last_option_letter) and not current_options[last_option_letter].get("img_url"):
                    current_options[last_option_letter]["img_url"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to option {last_option_letter}: {supa_url}")
                
                # 2. If we're in question context and question doesn't have image
                elif current_context == "question" and current_question and not current_question.get("question_img"):
                    current_question["question_img"] = supa_url
                    assigned = True
                    debug_logs.append(f"Assigned to question: {supa_url}")
                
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
                    # Force assign to last option if in option context and no image assigned
                    if current_context == "option" and last_option_letter and current_options.get(last_option_letter):
                        current_options[last_option_letter]["img_url"] = supa_url
                        debug_logs.append(f"FORCE ASSIGNED to option {last_option_letter}: {supa_url}")
            else:
                debug_logs.append(f"WARNING: Image detected but no more images available in data list or already processed")

    # Save the last question if it exists
    if current_question:
        debug_logs.append(f"Saving final question: {current_question['text'][:50]}...")
        # Debug option images
        for option_letter, option_data in current_options.items():
            if option_data.get("img_url"):
                debug_logs.append(f"Option {option_letter} has image: {option_data['img_url']}")
            else:
                debug_logs.append(f"Option {option_letter} has NO image")
        
        questions.append({
            "question": current_question["text"],
            "question_img": current_question.get("question_img"),
            "correct_answer": current_answer or "",
            "main_topic": current_main_topic or "",
            "sub_topic": current_sub_topic or "",
            "options": current_options
        })
    
    debug_logs.append(f"Total questions processed: {len(questions)}")
    debug_logs.append(f"Total images uploaded: {uploaded_images_count}")
    debug_logs.append(f"Uploaded filenames: {sorted(uploaded_filenames)}")
    debug_logs.append(f"Images uploaded with proper naming structure:")
    
    # Show uploaded images with their names
    for i, question in enumerate(questions, 1):
        if question.get("question_img"):
            debug_logs.append(f"  Q-{i}.png -> {question['question_img']}")
        for option_letter, option_data in question.get("options", {}).items():
            if option_data.get("img_url"):
                debug_logs.append(f"  Q-{i}-op-{option_letter}.png -> {option_data['img_url']}")

    # Check for any remaining unassigned images (shouldn't happen with well-formed docs)
    total_images = len(image_data_list)
    uploaded_count = len(uploaded_filenames)
    if uploaded_count < total_images:
        print(f"Warning: {total_images - uploaded_count} images were not assigned to questions/options.")
    
    # Remove the loop that was causing double uploads

    # Print debug logs for troubleshooting
    for log in debug_logs:
        print(log)
    
    return questions 