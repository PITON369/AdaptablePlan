using MongoDB.Bson.Serialization.Attributes;
using System;
using System.Collections.Generic;

namespace AdaptablePlan.Core.Models;

// Общая версия на каждый вид (месяц и год), без привязки к конкретной дате.
// В Mongo enum хранится как int: при перестановке членов старые данные
// меняют смысл — при изменении порядка пересеять коллекцию.
public enum PlanPageKind
{
    Month,
    Year,
}

// Экран "Планы" (цели и задачи): фиксированные секции-чеклисты, сферы
// с вложенными пунктами, справочные списки и сетка 4 недель по дням.
[BsonIgnoreExtraElements]
public class PlanPage : IOwnedEntity
{
    public Guid Id { get; set; }
    public Guid OwnerId { get; set; }
    public PlanPageKind Kind { get; set; }
    public List<PlanEntry> Learn { get; set; } = new();
    public List<PlanEntry> Improve { get; set; } = new();
    public List<PlanEntry> Try { get; set; } = new();
    public List<PlanEntry> Achieve { get; set; } = new();
    public List<PlanSphere> Spheres { get; set; } = new();
    public List<PlanEntry> Articles { get; set; } = new();
    public List<PlanEntry> Courses { get; set; } = new();
    public List<PlanEntry> Events { get; set; } = new();
    public List<PlanMonthCell> Months { get; set; } = new();
    public List<PlanDateCell> DayPlans { get; set; } = new();
}

[BsonIgnoreExtraElements]
public class PlanEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsDone { get; set; }
}

// Сфера, которую хочется прокачать (Профессия, Спорт, Язык, свои),
// со своим списком того, что конкретно прокачивать.
[BsonIgnoreExtraElements]
public class PlanSphere
{
    public Guid Id { get; set; }

    // Ключ локализации дефолтной сферы ("Профессия" и т.п.); пусто - имя написал пользователь.
    public string LocKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<PlanEntry> Items { get; set; } = new();
}

// План на конкретную дату (сетка дней месяца): привязан к дате, а не
// к ячейке недели, поэтому не перескакивает на соседние месяцы.
[BsonIgnoreExtraElements]
public class PlanDateCell
{
    public DateTime Date { get; set; }
    public List<PlanEntry> Items { get; set; } = new();
}

// Ячейка месяца годового плана (1..12) со своими пунктами.
[BsonIgnoreExtraElements]
public class PlanMonthCell
{
    public int Month { get; set; }
    public List<PlanEntry> Items { get; set; } = new();
}
