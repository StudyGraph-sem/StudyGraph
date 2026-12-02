import { useAuthStore } from '@/stores/auth'
import type { RoadmapGraph, StudyStatus, Topic, TopicInput, TopicLink } from '@/types/graph'
import type { RoadmapSummary, Subject } from '@/types/subjects'

export function useGraphApi() {
  const auth = useAuthStore()
  const id = encodeURIComponent
  return {
    roadmap: (roadmapId: string) => auth.authorizedRequest<RoadmapSummary>(`/roadmaps/${id(roadmapId)}`),
    subject: (subjectId: string) => auth.authorizedRequest<Subject>(`/subjects/${id(subjectId)}`),
    graph: (roadmapId: string) => auth.authorizedRequest<RoadmapGraph>(`/roadmaps/${id(roadmapId)}/graph`),
    createTopic: (roadmapId: string, input: TopicInput) =>
      auth.authorizedRequest<Topic>(`/roadmaps/${id(roadmapId)}/topics`, { method: 'POST', body: JSON.stringify(input) }),
    updateTopic: (topicId: string, input: TopicInput) =>
      auth.authorizedRequest<Topic>(`/topics/${id(topicId)}`, { method: 'PUT', body: JSON.stringify(input) }),
    deleteTopic: (topicId: string) => auth.authorizedRequest<void>(`/topics/${id(topicId)}`, { method: 'DELETE' }),
    updateStatus: (topicId: string, studyStatus: StudyStatus) =>
      auth.authorizedRequest<Topic>(`/topics/${id(topicId)}/status`, { method: 'PATCH', body: JSON.stringify({ studyStatus }) }),
    createLink: (roadmapId: string, parentTopicId: string, childTopicId: string) =>
      auth.authorizedRequest<TopicLink>(`/roadmaps/${id(roadmapId)}/dependencies`, { method: 'POST', body: JSON.stringify({ parentTopicId, childTopicId }) }),
    deleteLink: (roadmapId: string, parentTopicId: string, childTopicId: string) =>
      auth.authorizedRequest<void>(`/roadmaps/${id(roadmapId)}/dependencies/${id(parentTopicId)}/${id(childTopicId)}`, { method: 'DELETE' }),
  }
}
