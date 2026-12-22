namespace DayByDay.Models.Security.Dtos.Admin;

// What one area holds in the object store. Unreferenced files are stored but nothing names them, and Sweep removes them.
public sealed record StorageAreaDto(string Name, int Objects, long Bytes, int Unreferenced);
