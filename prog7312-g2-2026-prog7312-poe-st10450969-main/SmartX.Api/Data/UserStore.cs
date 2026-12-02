using SmartX.Api.Models;

namespace SmartX.Api.Data;

public class UserStore
{
    public List<User> Users { get; } = new()
    {
        new User { Username = "admin", Password = "admin123" }
    };

    public Dictionary<string, string> ActiveTokens { get; } = new();
}