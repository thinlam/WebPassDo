import { useMutation, useQuery } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import { apiClient } from '../../api/client'
import { ordersApi } from '../../features/orders/api'
import { formatDate } from '../../lib/orderStatus'
import type { OrderDetail } from '../../types'
import { getErrorMessage } from '../../utils/api'
import { Button, Input } from '../common/ui'

/** Order proofs are private: fetch them with the auth header and show a local object URL. */
export function ProofImage({ url, label }: { url: string; label: string }) {
  const isPrivate = url.startsWith('/api/attachments/')
  const query = useQuery({
    queryKey: ['attachment', url],
    queryFn: async () =>
      (await apiClient.get<Blob>(url.replace(/^\/api/, ''), { responseType: 'blob' })).data,
    enabled: isPrivate,
    staleTime: Infinity,
  })
  const [src, setSrc] = useState('')

  useEffect(() => {
    if (!query.data) return
    const objectUrl = URL.createObjectURL(query.data)
    setSrc(objectUrl)
    return () => URL.revokeObjectURL(objectUrl)
  }, [query.data])

  return (
    <div className="mt-2">
      <p className="text-xs text-muted">{label}</p>
      {!isPrivate && (
        // Proofs created before private uploads are arbitrary links: never auto-load them.
        <a href={url} target="_blank" rel="noopener noreferrer" className="break-all text-forest underline">
          {url}
        </a>
      )}
      {query.isError && <p className="text-xs text-rose-700">Không tải được ảnh.</p>}
      {src && <img src={src} alt={label} className="mt-1 max-w-xs rounded-lg" />}
    </div>
  )
}

function FilePicker({ label, disabled, onPick }: { label: string; disabled: boolean; onPick: (file: File) => void }) {
  return (
    <label className="block space-y-1 text-sm">
      <span className="font-medium text-ink">{label}</span>
      <input
        type="file"
        accept="image/jpeg,image/png,image/webp,image/gif"
        disabled={disabled}
        onChange={(e) => {
          const file = e.target.files?.[0]
          if (file) onPick(file)
          e.target.value = ''
        }}
        className="block w-full text-sm"
      />
    </label>
  )
}

type Props = { order: OrderDetail; isBuyer: boolean; isSeller: boolean; onChanged: () => void }

export function PaymentPanels({ order: o, isBuyer, isSeller, onChanged }: Props) {
  const [error, setError] = useState('')
  const [reason, setReason] = useState('')
  const [account, setAccount] = useState({ bankName: '', accountNumber: '', accountHolderName: '' })

  const run = useMutation({
    mutationFn: (fn: () => Promise<unknown>) => fn(),
    onSuccess: () => {
      setError('')
      setReason('')
      onChanged()
    },
    onError: (err) => setError(getErrorMessage(err)),
  })

  const deadline =
    o.paymentDueAt
      ? ['Hạn thanh toán', o.paymentDueAt]
      : o.sellerConfirmDueAt
        ? ['Hạn người bán xác nhận', o.sellerConfirmDueAt]
        : o.prepareDueAt
          ? ['Hạn chuẩn bị hàng', o.prepareDueAt]
          : o.handoverDueAt
            ? ['Hạn bàn giao', o.handoverDueAt]
            : o.autoCompleteAt
              ? ['Tự hoàn tất lúc', o.autoCompleteAt]
              : null

  const awaitingProof = o.status === 'AwaitingPayment' && o.paymentMethod === 'BankTransfer'

  return (
    <div className="mt-3 space-y-3 text-sm">
      {deadline && (
        <p className="font-medium text-ink">
          {deadline[0]}: {formatDate(deadline[1])}
        </p>
      )}
      {o.payment?.proofImageUrl && <ProofImage url={o.payment.proofImageUrl} label="Minh chứng thanh toán" />}

      {isBuyer && awaitingProof && (
        <FilePicker
          label="Tải ảnh minh chứng chuyển khoản"
          disabled={run.isPending}
          onPick={(file) =>
            run.mutate(async () => {
              const attachment = await ordersApi.uploadAttachment(o.id, 'PaymentProof', file)
              await ordersApi.paymentProof(o.id, attachment.id)
            })
          }
        />
      )}

      {isSeller && awaitingProof && o.paymentStatus === 'AwaitingConfirmation' && (
        <div className="flex flex-wrap items-end gap-2">
          <Input label="Lý do từ chối minh chứng" value={reason} onChange={(e) => setReason(e.target.value)} />
          <Button
            variant="danger"
            disabled={!reason.trim() || run.isPending}
            onClick={() => run.mutate(() => ordersApi.rejectPaymentProof(o.id, reason))}
          >
            Từ chối minh chứng
          </Button>
        </div>
      )}

      {o.refundAccount && (
        <div className="rounded-lg border border-line bg-sand/30 p-3">
          <p className="font-medium">Tài khoản nhận hoàn tiền</p>
          <p>Ngân hàng: {o.refundAccount.bankName}</p>
          <p>STK: {o.refundAccount.accountNumber}</p>
          <p>Chủ TK: {o.refundAccount.accountHolderName}</p>
        </div>
      )}
      {o.payment?.refundProofUrl && <ProofImage url={o.payment.refundProofUrl} label="Minh chứng hoàn tiền" />}

      {isBuyer && o.paymentStatus === 'RefundPending' && (
        <div className="space-y-2">
          <p className="font-medium">{o.refundAccount ? 'Cập nhật' : 'Nhập'} tài khoản nhận hoàn tiền</p>
          <Input
            label="Ngân hàng"
            value={account.bankName}
            onChange={(e) => setAccount((a) => ({ ...a, bankName: e.target.value }))}
          />
          <Input
            label="Số tài khoản"
            value={account.accountNumber}
            onChange={(e) => setAccount((a) => ({ ...a, accountNumber: e.target.value }))}
          />
          <Input
            label="Chủ tài khoản"
            value={account.accountHolderName}
            onChange={(e) => setAccount((a) => ({ ...a, accountHolderName: e.target.value }))}
          />
          <Button
            disabled={Object.values(account).some((v) => !v.trim()) || run.isPending}
            onClick={() => run.mutate(() => ordersApi.setRefundAccount(o.id, account))}
          >
            Lưu tài khoản
          </Button>
        </div>
      )}

      {isSeller && o.paymentStatus === 'RefundPending' && (
        <FilePicker
          label="Tải ảnh minh chứng đã hoàn tiền"
          disabled={run.isPending}
          onPick={(file) =>
            run.mutate(async () => {
              const attachment = await ordersApi.uploadAttachment(o.id, 'RefundProof', file)
              await ordersApi.refundProof(o.id, attachment.id)
            })
          }
        />
      )}

      {error && <p className="text-rose-700">{error}</p>}
    </div>
  )
}
