namespace AppTemplate.UseCases.Authentication.ForgotPassword;

public record ForgotPasswordCommand(string Email) : ICommand<Result>;
