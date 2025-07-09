from fastapi import FastAPI
from aptitude import aptitude
from fastapi.middleware.cors import CORSMiddleware
app = FastAPI()
app.include_router(aptitude)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

@app.get("/")
def read_root():
    return {"message": "Hello, World!"}


