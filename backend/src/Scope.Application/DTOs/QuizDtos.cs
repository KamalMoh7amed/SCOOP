namespace Scope.Application.DTOs;

public record QuestionDto(string Text, List<string> Options, int CorrectIndex, int Seconds);
public record QuizDto(string Title, List<QuestionDto> Questions);
public record AnswerDto(int QuestionId, int SelectedIndex);
