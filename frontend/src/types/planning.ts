export type TaskStatus = 'Todo' | 'InProgress' | 'Completed'
export type TaskPriority = 'Low' | 'Normal' | 'High'

export interface StudyTaskInput {
  title: string
  description: string | null
  priority: TaskPriority
  dueAt: string | null
}

export interface StudyTask extends StudyTaskInput {
  id: string
  userId: string
  status: TaskStatus
  createdAt: string
  updatedAt: string
  completedAt: string | null
  isOverdue: boolean
}

export interface TaskFilters {
  status?: TaskStatus
  priority?: TaskPriority
  overdue?: boolean
  dueDescending?: boolean
  page: number
  pageSize: number
}

export interface Page<T> {
  items: T[]
  totalCount: number
  page: number
  pageSize: number
}

export interface ScopeProgress {
  id: string
  title: string
  totalTopics: number
  completedTopics: number
  percentage: number
}

export interface LearningStatistics {
  isAvailable: boolean
  unavailableReason: string | null
  totalTopics: number | null
  completedTopics: number | null
  incompleteTopics: number | null
  percentage: number | null
  subjects: ScopeProgress[] | null
  roadmaps: ScopeProgress[] | null
}

export interface Statistics {
  userId: string
  generatedAt: string
  tasks: {
    totalTasks: number
    completedTasks: number
    incompleteTasks: number
    overdueTasks: number
    upcomingDeadlines: StudyTask[]
  }
  learning: LearningStatistics
}

export interface ProgressReport {
  title: string
  user: { id: string; displayName: string }
  scopeTitle: string | null
  statistics: Statistics
  tasks: StudyTask[]
}

export interface ProgressHistoryEvent {
  eventId: string
  topicId: string
  roadmapId: string
  occurredAt: string
  version: number
}
