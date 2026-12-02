import type { RoadmapGraph } from '@/types/graph'

export interface Point { x: number; y: number }

export function topicPositions(graph: RoadmapGraph): Map<string, Point> {
  const children = new Map(graph.topics.map((topic) => [topic.id, [] as string[]]))
  const hasParent = new Set<string>()
  for (const link of graph.links) {
    if (!children.has(link.parentTopicId) || !children.has(link.childTopicId)) continue
    children.get(link.parentTopicId)!.push(link.childTopicId)
    hasParent.add(link.childTopicId)
  }
  const fallback = new Map<string, Point>()
  const visited = new Set<string>()
  let nextRow = 0
  const roots = graph.topics.filter((topic) => !hasParent.has(topic.id)).map((topic) => topic.id)
  for (const root of [...roots, ...graph.topics.map((topic) => topic.id)]) {
    if (visited.has(root)) continue
    const stack: { id: string; depth: number; done: boolean }[] = [{ id: root, depth: 0, done: false }]
    while (stack.length) {
      const current = stack.pop()!
      if (current.done) {
        const childPoints = children.get(current.id)!.map((id) => fallback.get(id)).filter((point): point is Point => !!point)
        const y = childPoints.length ? childPoints.reduce((total, point) => total + point.y, 0) / childPoints.length : nextRow++ * 110
        fallback.set(current.id, { x: current.depth * 240, y })
        continue
      }
      if (visited.has(current.id)) continue
      visited.add(current.id)
      stack.push({ ...current, done: true })
      for (const child of [...children.get(current.id)!].reverse()) {
        if (!visited.has(child)) stack.push({ id: child, depth: current.depth + 1, done: false })
      }
    }
  }
  return new Map(graph.topics.map((topic) => {
    const point = fallback.get(topic.id) ?? { x: 0, y: 0 }
    return [topic.id, { x: topic.positionX ?? point.x, y: topic.positionY ?? point.y }]
  }))
}
