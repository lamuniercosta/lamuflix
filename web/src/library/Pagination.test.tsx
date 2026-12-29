import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import Pagination from './Pagination';

describe('Pagination', () => {
  it('shows an empty range when the requested page is past the end', () => {
    render(<Pagination page={3} pageSize={24} totalCount={2} setPage={() => undefined} />);

    expect(screen.getByText('Showing 0–0 of 2')).toBeInTheDocument();
    expect(screen.getByText('This page is past the end of the results.')).toBeInTheDocument();
  });

  it('keeps the exact range for a normal last page', () => {
    const setPage = vi.fn();
    render(<Pagination page={2} pageSize={24} totalCount={25} setPage={setPage} />);

    expect(screen.getByText('Showing 25–25 of 25')).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: 'Previous' }));
    expect(setPage).toHaveBeenCalledWith(1);
  });
});
