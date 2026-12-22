using MongoDB.Bson.Serialization.Attributes;
using System;

namespace AdaptablePlan.Core.Models;

[BsonIgnoreExtraElements]
public class User
{
    public Guid Id { get; set; }
    public string Login { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public bool IsAdmin { get; set; }
    public DateTime CreatedAt { get; set; }
}
