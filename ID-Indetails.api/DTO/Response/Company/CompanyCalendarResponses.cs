namespace ID_Indetails.api.DTO.Response.Company;

/// <summary>A year of Design work across the company: the minutes logged each day, for the company calendar's shading.</summary>
public sealed record CompanyCalendarYearResponse(int Year, IReadOnlyList<CompanyCalendarDayTotalResponse> Days);

/// <summary>A day with work: the minutes logged on it (by the day each entry starts) and by how many people.</summary>
public sealed record CompanyCalendarDayTotalResponse(DateOnly Day, int Minutes, int People);

/// <summary>One day of Design work across the company: the projects worked on, by whom, in which department and when.</summary>
public sealed record CompanyCalendarDayResponse(
    DateOnly Day,
    string? Holiday,
    int Minutes,
    IReadOnlyList<CompanyCalendarProjectResponse> Projects,
    IReadOnlyList<CompanyCalendarDepartmentResponse> Departments);

/// <summary>A project's work that day, most minutes first, with the people who logged it.</summary>
public sealed record CompanyCalendarProjectResponse(
    long Id,
    string Title,
    string Code,
    string? Tint,
    int Minutes,
    IReadOnlyList<CompanyCalendarPersonResponse> People);

/// <summary>A person's work on the project that day, in the department the hours were logged in (null for none).</summary>
public sealed record CompanyCalendarPersonResponse(
    long Id,
    string Name,
    string? Department,
    int Minutes,
    IReadOnlyList<CompanyCalendarEntryResponse> Entries);

public sealed record CompanyCalendarEntryResponse(long Id, DateTime StartedAt, DateTime EndedAt, int Minutes, string Description);

/// <summary>A department's minutes that day across every project (null name: people with no department).</summary>
public sealed record CompanyCalendarDepartmentResponse(string? Name, int Minutes, int People);
