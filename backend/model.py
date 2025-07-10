from pydantic import BaseModel


class AptitudeQuestionModel(BaseModel):
    question: str
    question_img: str | None = None
    correct_answer: str
    main_topic: str
    sub_topic: str
    options: dict


class TechnicalQuestionModel(BaseModel):
    question: str
    question_img: str | None = None
    correct_answer: str
    main_topic: str
    options: dict
