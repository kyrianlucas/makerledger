import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './api.models';

/**
 * Turns any failed API call into one sentence a person can read.
 * The API answers errors as "problem details" ({ title, detail, errors }), so we use those words when we have them.
 */
export function describeError(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) {
    return 'Something went wrong. Please try again.';
  }

  if (error.status === 0) {
    return "Can't reach the MakerLedger server. Is the API running?";
  }

  const problem = (typeof error.error === 'object' && error.error !== null ? error.error : {}) as ProblemDetails;
  const fieldErrors = problem.errors ? Object.values(problem.errors).flat() : [];

  if (fieldErrors.length > 0) {
    return fieldErrors.join(' ');
  }

  if (problem.detail) {
    return problem.title ? `${problem.title}: ${problem.detail}` : problem.detail;
  }

  if (problem.title) {
    return problem.title;
  }

  switch (error.status) {
    case 401:
      return 'Please log in again.';
    case 404:
      return "That item doesn't exist (or isn't yours).";
    case 409:
      return 'That conflicts with something that already exists.';
    default:
      return `The server answered with an error (${error.status}).`;
  }
}
