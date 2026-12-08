import { useState } from 'react';
import './user_header.less';

interface UserHeaderProps {
  name: string;
  /** The Google picture address; without it, or when it cannot load, the first letter of the name shows. */
  picture: string | null;
}

/** The picture and the name of the logged-in user, side by side, above a line at the top of the menu. */
const UserHeader = ({ name, picture }: UserHeaderProps) => {
  const [hasPictureFailed, setHasPictureFailed] = useState(false);
  const showsPicture = picture !== null && picture !== '' && !hasPictureFailed;

  return (
    <div className="user-header">
      {showsPicture ? (
        <img
          className="user-header__picture"
          src={picture}
          alt={name}
          referrerPolicy="no-referrer"
          onError={() => setHasPictureFailed(true)}
        />
      ) : (
        <span className="user-header__picture user-header__picture--placeholder" role="img" aria-label={name}>
          {name.trim().charAt(0).toUpperCase()}
        </span>
      )}
      <span className="user-header__name">{name}</span>
    </div>
  );
};

export default UserHeader;
