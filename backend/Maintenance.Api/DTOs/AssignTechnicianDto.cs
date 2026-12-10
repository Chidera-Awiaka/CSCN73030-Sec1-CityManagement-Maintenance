namespace Maintenance.Api.DTOs;

public class AssignTechnicianDto
{
    public int TechnicianId { get; set; }

    public string TechnicianName { get; set; } = "";
}

/// <summary>Maintenance verifies the staff number and reads the display name from HR.</summary>
public sealed record AssignStaffDto(string StaffNumber);
