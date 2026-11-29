import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { describe, expect, it } from 'vitest';
import { ApiService } from '../../core/api.service';
import { AdminPage } from './admin';

const ticket = {
  id: '22222222-2222-2222-2222-222222222222',
  conversationId: '11111111-1111-1111-1111-111111111111',
  reason: 'Please review this return.',
  summary: 'Customer asked for a person.',
  status: 'Open',
  createdAt: '2026-11-28T00:00:00Z',
  updatedAt: '2026-11-28T00:00:00Z',
};

describe('AdminPage', () => {
  it('shows a ticket transcript and can close it', () => {
    const closed = { ...ticket, status: 'Closed' };
    TestBed.configureTestingModule({
      imports: [AdminPage],
      providers: [
        provideRouter([]),
        {
          provide: ApiService,
          useValue: {
            metrics: () => of({ totalConversations: 1, resolvedConversations: 0, escalatedConversations: 1, averageResponseMs: null, commonQueries: [] }),
            tickets: () => of([ticket]),
            messages: () => of([{ id: 'm1', role: 'Customer', content: 'I need a person to look at my return.', createdAt: '2026-11-28T00:00:00Z', citations: [] }]),
            updateTicket: () => of(closed),
          },
        },
      ],
    });
    const fixture = TestBed.createComponent(AdminPage);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Please review this return.');

    fixture.componentInstance.open(ticket);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('I need a person to look at my return.');

    fixture.componentInstance.setStatus(ticket, { target: { value: 'Closed' } } as unknown as Event);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('Closed');
  });
});
