from fastapi import FastAPI
from aptitude import aptitude
from fastapi.middleware.cors import CORSMiddleware
from technical import technical

app = FastAPI()
app.include_router(aptitude)
app.include_router(technical)
app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)

@app.get("/")
def read_root():
    return {"404 Not Found"}


