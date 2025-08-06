#!/usr/bin/env python3

import sys
import os

# Add the current directory to Python path
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

try:
    print("Testing HR interview import...")
    from round_3.hr_interview import hr_interview
    print("✅ HR interview router imported successfully")
    print(f"Routes: {[route.path for route in hr_interview.routes]}")
except Exception as e:
    print(f"❌ Error importing HR interview router: {e}")
    import traceback
    traceback.print_exc() 