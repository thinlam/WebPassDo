import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { EmptyState, Section, Spinner } from '../components/common/ui'
import { returnsApi } from '../features/orders/returnsApi'
import { PARTY_LABELS, formatDate, getStatusLabel } from '../lib/orderStatus'

const ESCALATIONS: Record<string, string> = {
  PaymentProofPending: 'Người bán chưa xử lý minh chứng thanh toán',
  RefundOverdue: 'Người bán quá hạn hoàn tiền',
}

export function AdminDisputesPage() {
  const disputes = useQuery({ queryKey: ['admin', 'disputes'], queryFn: returnsApi.adminDisputes })
  const escalations = useQuery({ queryKey: ['admin', 'escalations'], queryFn: returnsApi.adminEscalations })

  if (disputes.isLoading || escalations.isLoading) return <Spinner />
  if (disputes.isError || escalations.isError) return <EmptyState title="Không tải được hàng đợi quản trị" />

  return (
    <Section>
      <h2 className="mb-4 font-display text-2xl text-ink">Khiếu nại và đơn cần xử lý</h2>
      <h3 className="mb-2 font-medium text-ink">Khiếu nại đang mở</h3>
      {disputes.data?.length === 0 && <p className="text-sm text-muted">Không có khiếu nại nào.</p>}
      <ul className="space-y-2">
        {disputes.data?.map((d) => (
          <li key={d.id} className="rounded-xl border border-line p-3 text-sm">
            <Link to={`/orders/${d.orderId}`} className="font-medium text-forest underline">
              {d.orderCode}
            </Link>{' '}
            · {getStatusLabel(d.orderStatus)} · mở bởi {PARTY_LABELS[d.openedByType] ?? d.openedByType}
            <p>{d.reasonNote}</p>
            <p className={d.overdue ? 'text-rose-700' : 'text-muted'}>Hạn xử lý: {formatDate(d.resolveDueAt)}</p>
          </li>
        ))}
      </ul>

      <h3 className="mb-2 mt-6 font-medium text-ink">Đơn quá hạn phản hồi</h3>
      {escalations.data?.length === 0 && <p className="text-sm text-muted">Không có đơn nào.</p>}
      <ul className="space-y-2">
        {escalations.data?.map((e) => (
          <li key={`${e.orderId}-${e.type}`} className="rounded-xl border border-line p-3 text-sm">
            <Link to={`/orders/${e.orderId}`} className="font-medium text-forest underline">
              {e.orderCode}
            </Link>{' '}
            · {ESCALATIONS[e.type] ?? e.type} · từ {formatDate(e.since)}
          </li>
        ))}
      </ul>
    </Section>
  )
}
