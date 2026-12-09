import { useAuthStore } from '@/stores/auth'
import type { RoadmapGraph, StudyStatus, Topic, TopicInput, TopicLink } from '@/types/graph'
import type { RoadmapCopyResult, RoadmapSummary, Subject } from '@/types/subjects'
import { shareHeaders } from '@/features/graph/share'

export function useGraphApi() {
  const auth = useAuthStore()
  const id = encodeURIComponent
  return {
    chat: (topicId: string, subjectId: string, messages: { role: 'user' | 'assistant'; content: string }[]) =>
      auth.authorizedRequest<{ content: string }>(`/topics/${id(topicId)}/chat`, { method: 'POST', headers: shareHeaders(subjectId), body: JSON.stringify({ messages }) }),
    roadmap: (roadmapId: string, subjectId = '') => auth.authorizedRequest<RoadmapSummary>(`/roadmaps/${id(roadmapId)}`, { headers: shareHeaders(subjectId) }),
    subject: (subjectId: string) => auth.authorizedRequest<Subject>(`/subjects/${id(subjectId)}`, { headers: shareHeaders(subjectId) }),
    graph: (roadmapId: string, subjectId = '') => auth.authorizedRequest<RoadmapGraph>(`/roadmaps/${id(roadmapId)}/graph`, { headers: shareHeaders(subjectId) }),
    copy: (roadmapId: string, subjectId: string) => auth.authorizedRequest<RoadmapCopyResult>(`/roadmaps/${id(roadmapId)}/copy`, { method: 'POST', headers: shareHeaders(subjectId) }),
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
