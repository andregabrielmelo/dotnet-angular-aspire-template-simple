using AppTemplate.UseCases.Users;

namespace AppTemplate.Web.Endpoints.Users.Update;

public sealed class UpdateUserMapper : Mapper<UpdateUserRequest, UpdateUserResponse, UserDto>
{
    public override UpdateUserResponse FromEntity(UserDto e) =>
        new(new UserRecord(e.Id.Value, e.Name.Value, e.PhoneNumber?.ToString()));
}
