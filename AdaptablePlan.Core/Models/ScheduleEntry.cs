using MongoDB.Bson.Serialization.Attributes;
using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdaptablePlan.Core.Models;

[BsonIgnoreExtraElements]
public partial class ScheduleEntry : ObservableObject, IOwnedEntity
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }

    [ObservableProperty]
    private string _startTime = string.Empty;

    [ObservableProperty]
    private string _endTime = string.Empty;

    [ObservableProperty]
    private string _activity = string.Empty;
}
