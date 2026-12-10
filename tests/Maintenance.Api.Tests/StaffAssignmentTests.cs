using Maintenance.Api.Integration;
using Maintenance.Api.Services;
using Maintenance.Api.DTOs;

namespace Maintenance.Api.Tests;

public class StaffAssignmentTests
{
    [Fact]
    public void StaffNumberSurvivesRestartAndDoesNotCollideWithNumericAssignments()
    {
        var path = Path.Combine(Path.GetTempPath(), $"maintenance-test-{Guid.NewGuid()}.json");
        try
        {
            var service = new InterventionService(path);
            var first = service.Create(new CreateInterventionDto { Description = "First", Location = "King", IssueType = "Road" });
            var second = service.Create(new CreateInterventionDto { Description = "Second", Location = "King", IssueType = "Road" });
            service.AssignStaff(first.Id, "STF-0000101", "Employee");
            service.AssignTechnician(second.Id, 101, "Demo");
            var reloaded = new InterventionService(path);
            Assert.Equal(first.Id, Assert.Single(reloaded.GetAssignedToStaff("STF-0000101")).Id);
            Assert.Equal(second.Id, Assert.Single(reloaded.GetAssignedTo(101)).Id);
            service.AssignTechnician(first.Id, 101, "Demo");
            Assert.Null(service.GetById(first.Id)!.AssignedStaffNumber);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void OverlapsUseFullStaffNumber()
    {
        var service = new InterventionService();
        var first = service.Create(new CreateInterventionDto { Description = "First", Location = "King", IssueType = "Road" });
        var second = service.Create(new CreateInterventionDto { Description = "Second", Location = "King", IssueType = "Road" });
        var start = DateTime.UtcNow;
        service.AssignStaff(first.Id, "STF-0000101", "Employee");
        service.AssignStaff(second.Id, "STF-0000101", "Employee");
        service.ScheduleIntervention(first.Id, start, start.AddHours(2));
        service.ScheduleIntervention(second.Id, start.AddHours(1), start.AddHours(3));
        Assert.Contains(AssignmentConflicts.For(service.GetAll(), first), x => x.InterventionId == second.Id);
        Assert.False(StaffHrClient.ValidStaffNumber("../STF-0000101"));
    }
}
