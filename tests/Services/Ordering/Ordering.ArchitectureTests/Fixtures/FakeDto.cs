namespace Ordering.ArchitectureTests.Fixtures.DTOs;

/// <summary>Stands in for an application DTO, so the DTO rule can be shown to detect a leak.</summary>
public sealed record FakeDto(string Value);
