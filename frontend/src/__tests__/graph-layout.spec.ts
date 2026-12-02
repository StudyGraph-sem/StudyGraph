import { describe, expect, it } from 'vitest'
import { topicPositions } from '@/features/graph/layout'
import type { RoadmapGraph, Topic } from '@/types/graph'

function topic(id: string, x: number | null = null, y: number | null = null): Topic {
  return { id, roadmapId: 'r', title: id, importanceWeight: 1, description: null, level: null, positionX: x, positionY: y, studyStatus: 'not_started', isCompleted: false }
}

describe('Размещение тем', () => {
  it('располагает дерево и сохраняет заданные координаты', () => {
    const graph: RoadmapGraph = { roadmapId: 'r', topics: [topic('a', 31, 42), topic('b'), topic('c')], links: [{ roadmapId: 'r', parentTopicId: 'a', childTopicId: 'b' }, { roadmapId: 'r', parentTopicId: 'a', childTopicId: 'c' }], isCompleted: false }
    const positions = topicPositions(graph)
    expect(positions.get('a')).toEqual({ x: 31, y: 42 })
    expect(positions.get('b')!.x).toBeGreaterThan(0)
    expect(positions.get('b')!.y).not.toBe(positions.get('c')!.y)
  })
})
