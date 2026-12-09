<script setup lang="ts">
import cytoscape, { type Core, type ElementDefinition } from 'cytoscape'
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import type { RoadmapGraph } from '@/types/graph'
import { topicPositions, type Point } from './layout'
import { topicCard } from './node-card'

const props = defineProps<{ graph: RoadmapGraph; canEdit: boolean; busy: boolean; selectedTopicId: string | null; selectedLinkKey: string | null }>()
const emit = defineEmits<{
  selectTopic: [id: string | null]
  selectLink: [parentId: string, childId: string]
  moved: [id: string, position: Point, previous: Point]
}>()
const container = ref<HTMLDivElement | null>(null)
let cy: Core | null = null
let observer: ResizeObserver | null = null
let firstRender = true
const grabbed = new Map<string, Point>()

function syncSelection() {
  if (!cy) return
  cy.elements().removeClass('chosen')
  if (props.selectedTopicId) cy.getElementById(props.selectedTopicId).addClass('chosen')
  if (props.selectedLinkKey) cy.edges().filter((edge) => edge.data('key') === props.selectedLinkKey).addClass('chosen')
}
function render() {
  if (!cy) return
  const positions = topicPositions(props.graph)
  const previousCount = cy.nodes().length
  const childCounts = new Map<string, number>()
  const children = new Set<string>()
  for (const link of props.graph.links) {
    childCounts.set(link.parentTopicId, (childCounts.get(link.parentTopicId) ?? 0) + 1)
    children.add(link.childTopicId)
  }
  const elements: ElementDefinition[] = [
    ...props.graph.topics.map((topic) => ({
      data: { id: topic.id, card: topicCard(topic, childCounts.get(topic.id) ?? 0, !children.has(topic.id) && childCounts.has(topic.id)) },
      position: positions.get(topic.id),
    })),
    ...props.graph.links.map((link) => ({
      data: { id: `link:${link.parentTopicId}:${link.childTopicId}`, source: link.parentTopicId, target: link.childTopicId, key: `${link.parentTopicId}:${link.childTopicId}` },
    })),
  ]
  cy.batch(() => { cy!.elements().remove(); cy!.add(elements) })
  cy.autoungrabify(!props.canEdit || props.busy)
  syncSelection()
  if ((firstRender || previousCount === 0) && props.graph.topics.length) fit()
  firstRender = false
}
function resetPosition(id: string, position: Point) {
  cy?.getElementById(id).position(position)
}
function zoom(factor: number) {
  if (!cy) return
  cy.zoom({ level: Math.min(2, Math.max(.25, cy.zoom() * factor)), renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } })
}
function fit() {
  if (!cy || !cy.nodes().length) return
  cy.fit(undefined, 45)
  if (cy.zoom() > 1) cy.zoom({ level: 1, renderedPosition: { x: cy.width() / 2, y: cy.height() / 2 } })
}
defineExpose({ resetPosition })

onMounted(() => {
  if (!container.value) return
  cy = cytoscape({
    container: container.value,
    elements: [],
    layout: { name: 'preset' },
    minZoom: .25,
    maxZoom: 2,
    wheelSensitivity: .18,
    boxSelectionEnabled: false,
    style: [
      { selector: 'node', style: { shape: 'round-rectangle', width: 180, height: 64, 'background-color': '#ffffff', 'background-image': 'data(card)', 'background-fit': 'contain', 'border-width': 1, 'border-color': '#cccccc' } },
      { selector: 'edge', style: { width: 1.5, 'curve-style': 'unbundled-bezier', 'control-point-distances': 28, 'control-point-weights': .5, 'line-color': '#bcbcbc' } },
      { selector: 'node.chosen', style: { 'border-width': 2, 'border-color': '#292929', 'underlay-color': '#dddddd', 'underlay-opacity': 1, 'underlay-padding': 3 } },
      { selector: 'edge.chosen', style: { width: 3, 'line-color': '#363636' } },
    ],
  })
  cy.on('tap', 'node', (event) => emit('selectTopic', event.target.id()))
  cy.on('tap', 'edge', (event) => emit('selectLink', event.target.data('source'), event.target.data('target')))
  cy.on('tap', (event) => { if (event.target === cy) emit('selectTopic', null) })
  cy.on('grab', 'node', (event) => { grabbed.set(event.target.id(), { ...event.target.position() }) })
  cy.on('free', 'node', (event) => {
    const id = event.target.id()
    const previous = grabbed.get(id)
    grabbed.delete(id)
    if (!previous) return
    if (!props.canEdit || props.busy) { event.target.position(previous); return }
    const position = event.target.position()
    if (Math.abs(position.x - previous.x) < .001 && Math.abs(position.y - previous.y) < .001) return
    emit('moved', id, { x: position.x, y: position.y }, previous)
  })
  if (typeof ResizeObserver !== 'undefined') {
    observer = new ResizeObserver(() => cy?.resize())
    observer.observe(container.value)
  }
  render()
})
watch(() => props.graph, render)
watch(() => [props.selectedTopicId, props.selectedLinkKey], syncSelection)
watch(() => [props.canEdit, props.busy], () => cy?.autoungrabify(!props.canEdit || props.busy))
onBeforeUnmount(() => { observer?.disconnect(); cy?.destroy(); cy = null })
</script>

<template>
  <div class="canvas-shell">
    <div ref="container" class="canvas" role="img" aria-label="Граф тем роадмапа. Для выбора темы можно использовать список рядом с графом."></div>
    <div class="canvas-tools" aria-label="Масштаб графа">
      <button type="button" aria-label="Уменьшить граф" @click="zoom(.8)">−</button>
      <button type="button" aria-label="Увеличить граф" @click="zoom(1.25)">＋</button>
      <button type="button" aria-label="Показать весь граф" @click="fit">⛶</button>
    </div>
  </div>
</template>

<style scoped>
.canvas-shell{position:relative;min-height:0;flex:1;background:#fafafa;background-image:radial-gradient(#dededc 1px,transparent 1px);background-size:20px 20px;overflow:hidden}
.canvas{position:absolute;inset:0}
.canvas-tools{position:absolute;right:14px;top:14px;display:flex;gap:5px}
.canvas-tools button{border:1px solid #d5d5d2;border-radius:7px;background:#fff;color:#333;width:34px;height:34px;padding:0;margin:0;font:inherit;cursor:pointer}
.canvas-tools button:focus-visible{outline:2px solid #222;outline-offset:2px}
</style>
