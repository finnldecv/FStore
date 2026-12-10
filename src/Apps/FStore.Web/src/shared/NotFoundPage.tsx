import { Button } from 'react-bootstrap';
import { Link } from 'react-router-dom';
import { usePageTitle } from './usePageTitle';

export const NotFoundPage = () => {
  usePageTitle('Page not found', 'The page you are looking for does not exist.');
  return (
    <div className="py-5 text-center">
      <div className="not-found-code" aria-hidden="true">404</div>
      <h1 className="mt-2">Page not found</h1>
      <p className="text-muted mb-4">The page you are looking for does not exist or has moved.</p>
      <Button
        // eslint-disable-next-line @typescript-eslint/no-explicit-any
        as={Link as any}
        to="/"
        variant="primary"
        size="lg">
        Back to home
      </Button>
    </div>
  );
};
