import { Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Shown on pages that need a shop when you haven't created one yet. */
@Component({
  selector: 'app-no-shop',
  imports: [RouterLink],
  template: `
    <div class="card empty">
      <h2>Create your first shop</h2>
      <p>MakerLedger keeps each Etsy shop separate. Add one to get started.</p>
      <a class="button" routerLink="/shops">Add a shop</a>
    </div>
  `,
})
export class NoShop {}
