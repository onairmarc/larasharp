import * as React from 'react';

// MDX and react-helmet-async still reference the global JSX namespace from React 18.
declare global {
  export import JSX = React.JSX;
}
