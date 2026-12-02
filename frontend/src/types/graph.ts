export type StudyStatus = 'not_started' | 'in_progress' | 'completed'

export interface TopicInput {
  title: string
  importanceWeight: number
  description: string | null
  positionX: number | null
  positionY: number | null
  level: number | null
}

export interface Topic extends TopicInput {
  id: string
  roadmapId: string
  studyStatus: StudyStatus
  isCompleted: boolean
}

export interface TopicLink {
  roadmapId: string
  parentTopicId: string
  childTopicId: string
}

export interface RoadmapGraph {
  roadmapId: string
  topics: Topic[]
  links: TopicLink[]
  isCompleted: boolean
}
