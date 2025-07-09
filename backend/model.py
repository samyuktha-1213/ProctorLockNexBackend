from pydantic import BaseModel


class QuestionModel(BaseModel):
    question: str
    question_img: str | None = None
    correct_answer: str
    main_topic: str
    sub_topic: str
    options: dict
