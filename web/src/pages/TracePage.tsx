import { lazy, Suspense, useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router'
import { Alert } from '../components/Alert'
import { HexValue } from '../components/HexValue'
import { PinToCase } from '../components/PinToCase'
import { TransferDetail } from '../components/TransferDetail'
import { TransferTable } from '../components/TransferTable'
import { useI18n } from '../i18n/useI18n'
import { EvidenceKind, TraceStatus, type TraceGraphDto, type TraceJobDto } from '../models'
import type { Result } from '../services/result'
import { getTraceGraph, pollTrace } from '../services/traceService'
import { shorten } from '../utils/format'
import { toElements } from '../utils/graph'

// Code-split: the graph library loads only when a finished trace is shown.
const TraceGraphCanvas = lazy(() => import('../components/TraceGraphCanvas'))

type Selection = { type: 'edge'; id: string } | { type: 'node'; address: string } | null

export function TracePage() {
  const { id = '' } = useParams()
  const { messages, format } = useI18n()
  const t = messages.trace
  const [job, setJob] = useState<{ id: string; result: Result<TraceJobDto> } | null>(null)
  const [graph, setGraph] = useState<{ id: string; result: Result<TraceGraphDto> } | null>(null)
  const [selection, setSelection] = useState<Selection>(null)

  useEffect(() => pollTrace(id, (result) => setJob({ id, result })), [id])

  const current = job?.id === id ? job.result : null
  const completed = current?.ok === true && current.value.status === TraceStatus.Completed

  useEffect(() => {
    if (!completed) return
    let live = true
    void getTraceGraph(id).then((result) => {
      if (live) setGraph({ id, result })
    })
    return () => {
      live = false
    }
  }, [id, completed])

  const graphResult = graph?.id === id ? graph.result : null
  const loadedGraph = graphResult?.ok ? graphResult.value : null
  const elements = useMemo(
    () => (loadedGraph ? toElements(loadedGraph.nodes, loadedGraph.edges, messages.lookup.unknownToken) : null),
    [loadedGraph, messages.lookup.unknownToken],
  )

  if (current === null) {
    return (
      <p role="status" className="muted">
        {t.loadingGraph}
      </p>
    )
  }
  if (!current.ok) {
    return <Alert tone="error">{current.reason === 'notFound' || current.reason === 'invalid' ? t.notFound : current.reason === 'network' ? messages.errors.network : messages.errors.generic}</Alert>
  }

  const trace = current.value
  const selectedEdge = selection?.type === 'edge' ? (loadedGraph?.edges.find((edge) => String(edge.id) === selection.id) ?? null) : null
  const selectedAddress = selection?.type === 'node' ? selection.address : null

  return (
    <section aria-labelledby="trace-heading" className="stack">
      <div className="stack">
        <h1 id="trace-heading">{t.title}</h1>
        <p className="hex-block">
          <span className="muted">{t.seed}: </span>
          <Link to={`/lookup?q=${trace.seed}`}>
            <HexValue value={trace.seed} />
          </Link>
        </p>
        <TraceStatusLine trace={trace} />
      </div>

      {trace.status === TraceStatus.Failed ? <Alert tone="error">{format(t.failed, { error: trace.error ?? messages.errors.generic })}</Alert> : null}
      {trace.isPartial ? <Alert tone="info">{t.partial}</Alert> : null}

      {completed && graphResult === null ? (
        <p role="status" className="muted">
          {t.loadingGraph}
        </p>
      ) : null}
      {graphResult && !graphResult.ok ? <Alert tone="error">{messages.errors.generic}</Alert> : null}

      {loadedGraph && elements ? (
        loadedGraph.edges.length === 0 ? (
          <Alert tone="info">{t.empty}</Alert>
        ) : (
          <>
            <div className="trace-layout">
              <div className="stack">
                <p className="muted small">{t.graphHelp}</p>
                <Suspense
                  fallback={
                    <p role="status" className="muted">
                      {t.loadingGraph}
                    </p>
                  }
                >
                  <TraceGraphCanvas
                    elements={elements}
                    selectedEdgeId={selection?.type === 'edge' ? selection.id : null}
                    selectedAddress={selectedAddress}
                    onSelectEdge={(edgeId) => setSelection({ type: 'edge', id: edgeId })}
                    onSelectNode={(address) => setSelection({ type: 'node', address })}
                    label={format(t.graphLabel, { nodes: loadedGraph.nodes.length, edges: loadedGraph.edges.length })}
                  />
                </Suspense>
              </div>
              <div className="stack" aria-live="polite">
                {selectedEdge ? <TransferDetail edge={selectedEdge} /> : null}
                {selectedAddress ? (
                  <section className="card stack" aria-labelledby="node-heading">
                    <h2 id="node-heading" className="card-title">
                      {t.selectedAddress}
                    </h2>
                    <p className="hex-block">
                      <HexValue value={selectedAddress} />
                    </p>
                    <Link to={`/lookup?q=${selectedAddress}`}>{t.openLookup}</Link>
                    <PinToCase
                      key={selectedAddress}
                      kind={EvidenceKind.Address}
                      reference={selectedAddress}
                      defaultLabel={format(t.addressLabel, { address: shorten(selectedAddress) })}
                      submitLabel={t.pinAddress}
                    />
                  </section>
                ) : null}
                <PinToCase
                  kind={EvidenceKind.Trace}
                  reference={trace.id}
                  defaultLabel={format(t.traceLabel, { seed: shorten(trace.seed) })}
                  submitLabel={t.pinTrace}
                />
              </div>
            </div>
            <TransferTable
              edges={loadedGraph.edges}
              selectedEdgeId={selection?.type === 'edge' ? selection.id : null}
              onSelect={(edgeId) => setSelection({ type: 'edge', id: edgeId })}
            />
          </>
        )
      ) : null}
    </section>
  )
}

function TraceStatusLine({ trace }: { trace: TraceJobDto }) {
  const { messages, format } = useI18n()
  const t = messages.trace
  const tone = trace.status === TraceStatus.Completed ? 'badge-done' : trace.status === TraceStatus.Failed ? 'badge-failed' : ''
  return (
    <p className="status-line" role="status">
      <span>
        {t.statusLabel}: <span className={`badge ${tone}`}>{t.status[trace.status] ?? trace.status}</span>
      </span>
      <span className="muted">{format(t.expanded, { count: trace.addressesExpanded })}</span>
    </p>
  )
}
