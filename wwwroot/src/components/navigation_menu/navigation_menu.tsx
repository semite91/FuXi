import UserHeader from '../user_header/user_header';
import './navigation_menu.less';

export interface MenuItem {
  label: string;
  path: string;
}

export interface MenuUser {
  name: string;
  picture: string | null;
}

interface NavigationMenuProps {
  items: readonly MenuItem[];
  onSelect: (path: string) => void;
  /** The logged-in user, shown at the top. */
  user?: MenuUser | null;
  logoutLabel?: string;
  onLogout?: () => void;
}

/** A parchment sheet that unrolls from the menu button. The roll at its bottom edge travels down with it. */
const NavigationMenu = ({ items, onSelect, user = null, logoutLabel, onLogout }: NavigationMenuProps) => (
  <div className="navigation-menu" role="menu">
    <div className="navigation-menu__sheet">
      {user !== null && <UserHeader name={user.name} picture={user.picture} />}
      {items.map((item) => (
        <button
          key={item.path}
          type="button"
          className="navigation-menu__item"
          role="menuitem"
          onClick={() => onSelect(item.path)}
        >
          {item.label}
        </button>
      ))}
      {onLogout !== undefined && (
        <button type="button" className="navigation-menu__item" role="menuitem" onClick={onLogout}>
          {logoutLabel}
        </button>
      )}
    </div>
    <div className="navigation-menu__roll" aria-hidden="true" />
  </div>
);

export default NavigationMenu;
