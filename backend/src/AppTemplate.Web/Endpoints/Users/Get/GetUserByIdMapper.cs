using AppTemplate.UseCases.Users;

namespace AppTemplate.Web.Endpoints.Users.Get;

public sealed class GetUserByIdMapper : Mapper<GetUserByIdRequest, UserRecord, UserDto>
{
    public override UserRecord FromEntity(UserDto e) =>
        new(e.Id.Value, e.Name.Value, e.PhoneNumber?.ToString());
}
