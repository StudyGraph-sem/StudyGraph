namespace StudyGraph.Domain.Entities;

public sealed class NoteFile
{
    public Guid Id { get; set; }
    public Guid NoteId { get; set; }
    public Guid FileId { get; set; }

    public Note Note { get; set; } = null!;
    public FileAsset File { get; set; } = null!;
}