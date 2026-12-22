using System;

namespace AdaptablePlan.Core.Models;

// Данные принадлежат пользователю; репозитории в пользовательском
// контексте фильтруют и проставляют владельца по этому полю.
public interface IOwnedEntity
{
    Guid OwnerId { get; set; }
}
