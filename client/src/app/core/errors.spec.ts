import { HttpErrorResponse } from '@angular/common/http';
import { describeError } from './errors';

describe('describeError', () => {
  it('explains that the API is not running when there is no response at all', () => {
    expect(describeError(new HttpErrorResponse({ status: 0 }))).toContain("Can't reach");
  });

  it('joins validation messages from the API', () => {
    const error = new HttpErrorResponse({
      status: 400,
      error: { title: 'One or more validation errors occurred.', errors: { Name: ['Name is required.'], Unit: ['Unit is required.'] } },
    });
    expect(describeError(error)).toBe('Name is required. Unit is required.');
  });

  it('uses the title and detail of a problem', () => {
    const error = new HttpErrorResponse({ status: 409, error: { title: 'Product has sales', detail: 'Archive it instead.' } });
    expect(describeError(error)).toBe('Product has sales: Archive it instead.');
  });

  it('falls back to a sentence per status code', () => {
    expect(describeError(new HttpErrorResponse({ status: 404 }))).toContain("doesn't exist");
    expect(describeError(new HttpErrorResponse({ status: 500 }))).toContain('500');
  });

  it('handles errors that are not HTTP errors', () => {
    expect(describeError(new Error('boom'))).toContain('Something went wrong');
  });
});
