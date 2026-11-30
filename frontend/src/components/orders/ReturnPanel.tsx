import { useMutation } from '@tanstack/react-query'
import { useState } from 'react'
import { ordersApi } from '../../features/orders/api'
import { returnsApi } from '../../features/orders/returnsApi'
import { CONDITION_LABELS, PARTY_LABELS, formatDate } from '../../lib/orderStatus'
import type { OrderDetail } from '../../types'
import { getErrorMessage } from '../../utils/api'
import { Button, Input, Select } from '../common/ui'
import { ProofImage } from './PaymentPanels'

const REASONS: Record<string, string> = {
  NotReceived: 'Không nhận được hàng',
  NotAsDescribed: 'Không đúng mô tả',
  Damaged: 'Hư hỏng',
  Counterfeit: 'Nghi hàng giả',
  WrongItem: 'Giao sai hàng',
  Other: 'Khác',
}

const RESOLUTIONS: Record<string, string> = {
  SellerWins: 'Người bán đúng (hoàn tất đơn)',
  ReturnAndRefund: 'Trả hàng rồi hoàn tiền',
  RefundOnly: 'Hoàn tiền, không cần trả hàng',
}

type Props = { order: OrderDetail; isBuyer: boolean; isSeller: boolean; isAdmin: boolean; onChanged: () => void }

export function ReturnPanel({ order: o, isBuyer, isSeller, isAdmin, onChanged }: Props) {
  const [error, setError] = useState('')
  const [reasonCode, setReasonCode] = useState('NotAsDescribed')
  const [note, setNote] = useState('')
  const [files, setFiles] = useState<File[]>([])
  const [account, setAccount] = useState({ bankName: '', accountNumber: '', accountHolderName: '' })
  const [shipment, setShipment] = useState({ carrier: '', trackingCode: '' })
  const [resolution, setResolution] = useState('SellerWins')

  const run = useMutation({
    mutationFn: (fn: () => Promise<unknown>) => fn(),
    onSuccess: () => {
      setError('')
      setNote('')
      setFiles([])
      onChanged()
    },
    onError: (err) => setError(getErrorMessage(err)),
  })

  const uploadAll = () =>
    Promise.all(files.map(async (file) => (await ordersApi.uploadAttachment(o.id, 'Evidence', file)).id))

  const canOpen = isBuyer && o.status === 'Delivered'
  const caseOpen = ['ReturnRequested', 'Returning', 'Disputed'].includes(o.status)
  if (!canOpen && !o.returnRequest && !o.dispute) return null

  const caseReady = !!note.trim() && files.length > 0 && Object.values(account).every((v) => v.trim())
  const submitCase = (open: typeof returnsApi.requestReturn) =>
    run.mutate(async () =>
      open(o.id, { reasonCode, reasonNote: note, evidenceIds: await uploadAll(), refundAccount: account }),
    )

  return (
    <div className="space-y-3 rounded-2xl border border-line bg-white/80 p-4 text-sm">
      <h3 className="font-display text-lg text-ink">Trả hàng và khiếu nại</h3>

      {o.returnRequest && (
        <div>
          <p>
            Yêu cầu trả hàng: {REASONS[o.returnRequest.reasonCode] ?? o.returnRequest.reasonCode} —{' '}
            {o.returnRequest.reasonNote}
          </p>
          {o.returnRequest.sellerDueAt && <p>Hạn người bán phản hồi: {formatDate(o.returnRequest.sellerDueAt)}</p>}
          {o.status === 'Returning' && o.returnRequest.shipDueAt && !o.returnRequest.shippedAt && (
            <p>Hạn gửi trả: {formatDate(o.returnRequest.shipDueAt)}</p>
          )}
          {o.returnRequest.trackingCode && (
            <p>
              Gửi trả: {o.returnRequest.carrier} · {o.returnRequest.trackingCode}
            </p>
          )}
        </div>
      )}

      {o.dispute && (
        <div className="rounded-lg border border-line bg-sand/30 p-3">
          <p>
            Khiếu nại ({o.dispute.status === 'Open' ? 'đang mở' : 'đã giải quyết'}): {o.dispute.reasonNote}
          </p>
          {o.dispute.resolution && (
            <p>
              Phán quyết: {RESOLUTIONS[o.dispute.resolution]} — {o.dispute.resolutionNote}
            </p>
          )}
        </div>
      )}

      {o.items?.[0]?.descriptionSnapshot && (o.returnRequest || o.dispute) && (
        <p className="whitespace-pre-wrap text-muted">
          Mô tả lúc đặt hàng ({CONDITION_LABELS[o.items[0].conditionSnapshot ?? ''] ?? o.items[0].conditionSnapshot}): {o.items[0].descriptionSnapshot}
        </p>
      )}

      {o.evidence?.map((e, i) => (
        <div key={i}>
          <p className="text-muted">
            {PARTY_LABELS[e.role] ?? e.role} · {formatDate(e.createdAt)} {e.text}
          </p>
          {e.url && <ProofImage url={e.url} label="Bằng chứng" />}
        </div>
      ))}

      {(canOpen || (isSeller && ['ReturnRequested', 'Returning'].includes(o.status)) || caseOpen) && (
        <>
          <Input label="Nội dung / lý do" value={note} onChange={(e) => setNote(e.target.value)} />
          <label className="block">
            <span className="font-medium">Ảnh bằng chứng</span>
            <input
              key={files.length === 0 ? 'empty' : 'filled'}
              type="file"
              multiple
              accept="image/jpeg,image/png,image/webp,image/gif"
              onChange={(e) => setFiles(Array.from(e.target.files ?? []))}
              className="block w-full"
            />
          </label>
        </>
      )}

      {canOpen && (
        <div className="space-y-2">
          <Select label="Loại vấn đề" value={reasonCode} onChange={(e) => setReasonCode(e.target.value)}>
            {Object.entries(REASONS).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </Select>
          {(['bankName', 'accountNumber', 'accountHolderName'] as const).map((field) => (
            <Input
              key={field}
              label={{ bankName: 'Ngân hàng nhận hoàn', accountNumber: 'Số tài khoản', accountHolderName: 'Chủ tài khoản' }[field]}
              value={account[field]}
              onChange={(e) => setAccount((a) => ({ ...a, [field]: e.target.value }))}
            />
          ))}
          <div className="flex flex-wrap gap-2">
            <Button
              disabled={!caseReady || reasonCode === 'NotReceived' || run.isPending}
              onClick={() => submitCase(returnsApi.requestReturn)}
            >
              Yêu cầu trả hàng
            </Button>
            <Button variant="danger" disabled={!caseReady || run.isPending} onClick={() => submitCase(returnsApi.openDispute)}>
              Mở khiếu nại
            </Button>
          </div>
        </div>
      )}

      <div className="flex flex-wrap gap-2">
        {isBuyer && o.status === 'ReturnRequested' && (
          <Button disabled={run.isPending} onClick={() => run.mutate(() => returnsApi.withdraw(o.id))}>
            Rút yêu cầu trả hàng
          </Button>
        )}
        {isSeller && o.status === 'ReturnRequested' && (
          <>
            <Button disabled={run.isPending} onClick={() => run.mutate(() => returnsApi.accept(o.id))}>
              Chấp nhận trả hàng
            </Button>
            <Button
              variant="danger"
              disabled={!note.trim() || run.isPending}
              onClick={() => run.mutate(() => returnsApi.reject(o.id, note))}
            >
              Từ chối (chuyển khiếu nại)
            </Button>
          </>
        )}
        {isSeller && o.status === 'Returning' && (
          <>
            <Button
              disabled={!o.returnRequest?.shippedAt || run.isPending}
              onClick={() => run.mutate(() => returnsApi.received(o.id))}
            >
              Đã nhận hàng trả
            </Button>
            <Button
              variant="danger"
              disabled={!note.trim() || files.length === 0 || run.isPending}
              onClick={() => run.mutate(async () => returnsApi.reportIssue(o.id, note, await uploadAll()))}
            >
              Hàng trả có vấn đề
            </Button>
          </>
        )}
        {caseOpen && (isBuyer || isSeller) && (
          <Button
            disabled={(!note.trim() && files.length === 0) || run.isPending}
            onClick={() =>
              run.mutate(async () => {
                const ids = await uploadAll()
                if (ids.length === 0) return returnsApi.addEvidence(o.id, null, note)
                for (const id of ids) await returnsApi.addEvidence(o.id, id, note)
              })
            }
          >
            Bổ sung bằng chứng
          </Button>
        )}
      </div>

      {isBuyer && o.status === 'Returning' && (
        <div className="space-y-2">
          <Input label="Đơn vị vận chuyển trả hàng" value={shipment.carrier} onChange={(e) => setShipment((s) => ({ ...s, carrier: e.target.value }))} />
          <Input label="Mã vận đơn trả hàng" value={shipment.trackingCode} onChange={(e) => setShipment((s) => ({ ...s, trackingCode: e.target.value }))} />
          <Button
            disabled={!shipment.carrier.trim() || !shipment.trackingCode.trim() || run.isPending}
            onClick={() => run.mutate(() => returnsApi.ship(o.id, shipment.carrier, shipment.trackingCode))}
          >
            Xác nhận đã gửi trả
          </Button>
        </div>
      )}

      {isAdmin && o.status === 'Disputed' && o.dispute?.status === 'Open' && (
        <div className="space-y-2 border-t border-line pt-3">
          <Select label="Phán quyết" value={resolution} onChange={(e) => setResolution(e.target.value)}>
            {Object.entries(RESOLUTIONS).map(([code, label]) => (
              <option key={code} value={code}>
                {label}
              </option>
            ))}
          </Select>
          <p className="text-muted">Lý do phán quyết lấy từ ô “Nội dung / lý do”.</p>
          <Button
            disabled={!note.trim() || run.isPending}
            onClick={() => run.mutate(() => returnsApi.resolve(o.dispute!.id, resolution, note))}
          >
            Ra phán quyết
          </Button>
        </div>
      )}

      {error && <p className="text-rose-700">{error}</p>}
    </div>
  )
}
