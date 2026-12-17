using StudyGraph.Application.DTOs.Responses;
namespace StudyGraph.Application.Services.Interfaces;

public interface IPdfReportService
{
    byte[] Generate(ProgressReportResponse report);
}
