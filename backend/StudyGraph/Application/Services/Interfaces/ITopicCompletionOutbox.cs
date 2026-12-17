using StudyGraph.Application.Events;
namespace StudyGraph.Application.Services.Interfaces;

public interface ITopicCompletionOutbox
{
    void Enqueue(TopicCompleted message);
}
