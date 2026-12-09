import type { ReactNode } from 'react';
import { Breadcrumb } from 'react-bootstrap';
import { Link } from 'react-router-dom';

export interface Crumb {
  label: string;
  to?: string;
}

interface PageHeaderProps {
  title?: ReactNode;
  breadcrumb?: Crumb[];
  children?: ReactNode;
}

export const PageHeader = ({ title, breadcrumb, children }: PageHeaderProps) => (
  <div className="mb-4">
    {breadcrumb && breadcrumb.length > 0 && (
      <Breadcrumb listProps={{ className: 'mb-2' }}>
        {breadcrumb.map((c, i) =>
          c.to && i < breadcrumb.length - 1 ? (
            <li key={c.label} className="breadcrumb-item">
              <Link to={c.to}>{c.label}</Link>
            </li>
          ) : (
            <Breadcrumb.Item key={c.label} active>{c.label}</Breadcrumb.Item>
          )
        )}
      </Breadcrumb>
    )}
    {(title || children) && (
      <div className="d-flex flex-column flex-md-row justify-content-between align-items-md-center gap-3">
        {title && <h1 className="mb-0">{title}</h1>}
        {children}
      </div>
    )}
  </div>
);
