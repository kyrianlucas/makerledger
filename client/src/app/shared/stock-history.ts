import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, input } from '@angular/core';
import { StockMovement } from '../core/api.models';

/** The last few stock changes of one item, newest first, like a bank statement. */
@Component({
  selector: 'app-stock-history',
  imports: [DatePipe, DecimalPipe],
  template: `
    @if (movements().length === 0) {
      <p class="muted small">No stock changes yet.</p>
    } @else {
      <table>
        <thead><tr><th>When</th><th>Why</th><th class="num">Change</th><th class="num">After</th><th>Detail</th></tr></thead>
        <tbody>
          @for (m of movements(); track m.id) {
            <tr>
              <td class="small">{{ m.createdAt | date: 'MMM d, HH:mm' }}</td>
              <td>{{ m.reason }}</td>
              <td class="num">{{ m.change > 0 ? '+' : '' }}{{ m.change | number: '1.0-3' }}</td>
              <td class="num">{{ m.quantityAfter | number: '1.0-3' }}</td>
              <td class="small muted">{{ m.etsyOrderId ? 'Etsy order ' + m.etsyOrderId : (m.note ?? '') }}</td>
            </tr>
          }
        </tbody>
      </table>
    }
  `,
})
export class StockHistory {
  readonly movements = input.required<StockMovement[]>();
}
