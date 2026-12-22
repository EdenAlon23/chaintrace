import cytoscape, { type Core } from 'cytoscape'
import { useEffect, useRef } from 'react'
import type { GraphElements } from '../utils/graph'

export interface TraceGraphCanvasProps {
  elements: GraphElements
  selectedEdgeId: string | null
  selectedAddress: string | null
  onSelectEdge: (edgeId: string) => void
  onSelectNode: (address: string) => void
  label: string
}

/*
 * Cytoscape adds an inline <style> to <head> (for `position: relative` on its container) unless an
 * element with this id already exists. The CSP (style-src 'self') blocks inline styles and would
 * log a violation, so a placeholder takes that id and index.css carries the rule instead.
 */
const CYTOSCAPE_STYLESHEET_ID = '__________cytoscape_stylesheet'
if (typeof document !== 'undefined' && !document.getElementById(CYTOSCAPE_STYLESHEET_ID)) {
  const placeholder = document.createElement('meta')
  placeholder.id = CYTOSCAPE_STYLESHEET_ID
  document.head.append(placeholder)
}

/** Cytoscape draws on a canvas and cannot read CSS variables, so the palette is read once here. */
function palette(element: Element) {
  const style = getComputedStyle(element)
  const read = (name: string, fallback: string) => style.getPropertyValue(name).trim() || fallback
  return {
    text: read('--text', '#16181d'),
    muted: read('--muted', '#545b69'),
    border: read('--border', '#d4d8e0'),
    surface: read('--surface', '#ffffff'),
    accent: read('--accent', '#1d4ed8'),
    focus: read('--focus', '#f59e0b'),
  }
}

/**
 * The graph is a picture for sighted mouse users; the transfer table next to it carries the same
 * data for keyboard and screen-reader users, so the canvas itself is a labelled image.
 * This module is the only importer of cytoscape and is loaded with React.lazy, so the ~400 kB
 * library is fetched only when someone opens a trace.
 */
export default function TraceGraphCanvas({ elements, selectedEdgeId, selectedAddress, onSelectEdge, onSelectNode, label }: TraceGraphCanvasProps) {
  const container = useRef<HTMLDivElement>(null)
  const cy = useRef<Core | null>(null)
  const handlers = useRef({ onSelectEdge, onSelectNode })
  // Latest callbacks without rebuilding the graph when the parent re-renders.
  useEffect(() => {
    handlers.current = { onSelectEdge, onSelectNode }
  }, [onSelectEdge, onSelectNode])

  useEffect(() => {
    const host = container.current
    if (!host) return
    const colours = palette(host)
    const instance = cytoscape({
      container: host,
      elements: [...elements.nodes, ...elements.edges],
      style: [
        {
          selector: 'node',
          style: {
            width: 'data(size)',
            height: 'data(size)',
            'background-color': colours.surface,
            'border-width': 2,
            'border-color': colours.muted,
            label: 'data(label)',
            color: colours.text,
            'font-size': 10,
            'font-family': 'ui-monospace, Menlo, Consolas, monospace',
            'text-valign': 'bottom',
            'text-margin-y': 4,
            'min-zoomed-font-size': 7,
          },
        },
        { selector: 'node[depth = 0]', style: { 'border-color': colours.accent, 'border-width': 4 } },
        { selector: 'node[?contract]', style: { shape: 'round-rectangle' } },
        {
          selector: 'edge',
          style: {
            width: 1.5,
            'curve-style': 'bezier',
            'line-color': colours.muted,
            'line-opacity': 0.55,
            'target-arrow-color': colours.muted,
            'target-arrow-shape': 'triangle',
            'arrow-scale': 0.8,
            label: 'data(label)',
            'font-size': 9,
            color: colours.muted,
            'text-rotation': 'autorotate',
            'text-background-color': colours.surface,
            'text-background-opacity': 0.85,
            'text-background-padding': '2px',
            // Labels vanish when zoomed out, so a 500-edge graph stays readable and fast.
            'min-zoomed-font-size': 8,
          },
        },
        { selector: '.selected', style: { 'line-color': colours.focus, 'target-arrow-color': colours.focus, 'border-color': colours.focus, width: 3, 'z-index': 10 } },
      ],
      // Concentric rings: the seed in the middle, each hop one ring further out.
      layout: {
        name: 'concentric',
        concentric: (node) => elements.maxDepth - Number(node.data('depth')),
        levelWidth: () => 1,
        minNodeSpacing: 24,
        animate: false,
      },
      minZoom: 0.1,
      maxZoom: 4,
      wheelSensitivity: 0.3,
      boxSelectionEnabled: false,
      autoungrabify: false,
    })
    instance.on('tap', 'edge', (event) => handlers.current.onSelectEdge(String(event.target.id())))
    instance.on('tap', 'node', (event) => handlers.current.onSelectNode(String(event.target.id())))
    cy.current = instance
    return () => {
      instance.destroy()
      cy.current = null
    }
  }, [elements])

  useEffect(() => {
    const instance = cy.current
    if (!instance) return
    instance.elements('.selected').removeClass('selected')
    if (selectedEdgeId) instance.getElementById(selectedEdgeId).addClass('selected')
    if (selectedAddress) instance.getElementById(selectedAddress).addClass('selected')
  }, [selectedEdgeId, selectedAddress, elements])

  return <div ref={container} className="graph-canvas" role="img" aria-label={label} data-testid="trace-graph" />
}
