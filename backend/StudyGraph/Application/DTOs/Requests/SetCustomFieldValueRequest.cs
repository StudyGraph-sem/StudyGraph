using System.ComponentModel.DataAnnotations;

namespace StudyGraph.Application.DTOs.Requests;

public sealed record SetCustomFieldValueRequest(
    [property: Required]
    string Value
);