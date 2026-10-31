# Requirements Document

## Introduction

The Password Manager is a WPF desktop application built on .NET with a PostgreSQL backend. The application allows a single local user to store, categorize, and retrieve service credentials (service address, service name, username, and password). All stored credential data is encrypted at rest using a key derived from a master password. The application starts in a locked state and requires the user to authenticate with the master password before any credential data can be decrypted and viewed. The design emphasizes protection of sensitive data both at rest and while the application is running.

## Glossary

- **Password_Manager**: The complete WPF desktop application, including its user interface and data-access components.
- **Vault**: The logical collection of all stored credentials and categories belonging to the user, persisted in the PostgreSQL database in encrypted form.
- **Credential**: A stored record containing an optional service address, a service name, a username, and a password.
- **Service_Address**: An optional field identifying the network location of a service (for example, a URL or host name).
- **Service_Name**: A required human-readable label identifying the service associated with a Credential.
- **Category**: A user-defined grouping label used to organize Credentials.
- **Master_Password**: The secret phrase supplied by the user that is used to derive the encryption key and to unlock the Vault.
- **Master_Key**: The symmetric encryption key derived from the Master_Password and used to encrypt and decrypt Credential data.
- **Key_Derivation_Function**: The algorithm that transforms the Master_Password and a salt into the Master_Key.
- **Locked_State**: The application state in which Credential data is encrypted and not viewable.
- **Unlocked_State**: The application state in which the Master_Key is available in memory and Credential data can be decrypted and viewed.
- **Database**: The PostgreSQL instance that persists the encrypted Vault.
- **Encryption_Component**: The component of the Password_Manager responsible for encrypting and decrypting Credential data.

## Requirements

### Requirement 1: Master Password Setup

**User Story:** As a user, I want to set a master password when I first use the application, so that my vault is protected by a secret only I know.

#### Acceptance Criteria

1. WHEN the Password_Manager is started AND no Master_Password has been configured, THE Password_Manager SHALL prompt the user to create a Master_Password.
2. WHEN the user submits a new Master_Password, THE Encryption_Component SHALL derive the Master_Key from the Master_Password and a randomly generated salt of at least 128 bits using the Key_Derivation_Function.
3. THE Password_Manager SHALL store the salt and a verification value in the Database, and SHALL NOT store the Master_Password or the Master_Key in plaintext.
4. IF the user submits a Master_Password shorter than 12 characters or longer than 128 characters, THEN THE Password_Manager SHALL reject the Master_Password and display a message stating the minimum length requirement of 12 characters and maximum length requirement of 128 characters, and SHALL retain the user on the creation prompt without configuring a Master_Password.
5. WHEN the user submits a new Master_Password, THE Password_Manager SHALL require the user to confirm the Master_Password by entering the value a second time.
6. IF the confirmation entry does not match the initial Master_Password entry, THEN THE Password_Manager SHALL reject the submission, display a message indicating that the two entries do not match, and prompt the user to re-enter both values.
7. WHEN a submitted Master_Password satisfies the length requirement and matches its confirmation entry, THE Password_Manager SHALL complete the Master_Password setup within 5 seconds and indicate to the user that setup succeeded.

### Requirement 2: Unlocking the Vault

**User Story:** As a user, I want to unlock the application with my master password, so that only I can view my stored credentials.

#### Acceptance Criteria

1. WHEN the Password_Manager is started AND a Master_Password has been configured, THE Password_Manager SHALL enter the Locked_State.
2. WHILE the Password_Manager is in the Locked_State, THE Password_Manager SHALL NOT display any decrypted Credential data.
3. IF the user submits an empty Master_Password or a Master_Password longer than 128 characters in the Locked_State, THEN THE Password_Manager SHALL reject the submission with a validation message and SHALL NOT count the submission as a failed unlock attempt.
4. WHEN the user submits a non-empty Master_Password of valid length in the Locked_State, THE Encryption_Component SHALL derive a candidate Master_Key using the stored salt and the Key_Derivation_Function within 2 seconds.
5. IF the derived candidate Master_Key matches the stored verification value, THEN THE Password_Manager SHALL transition to the Unlocked_State and reset the count of consecutive failed unlock attempts to zero.
6. IF the derived candidate Master_Key does not match the stored verification value, THEN THE Password_Manager SHALL remain in the Locked_State, increment the count of consecutive failed unlock attempts by one, and display an authentication failure message.
7. WHEN the count of consecutive failed unlock attempts reaches five, THE Password_Manager SHALL disable further unlock attempts for 30 seconds.
8. WHEN the 30-second lockout period expires, THE Password_Manager SHALL re-enable unlock attempts and reset the count of consecutive failed unlock attempts to zero.

### Requirement 3: Locking the Vault

**User Story:** As a user, I want the application to lock, so that my credentials are protected when I step away.

#### Acceptance Criteria

1. WHEN the user selects the lock action, THE Password_Manager SHALL transition to the Locked_State within 1 second.
2. WHEN the Password_Manager transitions to the Locked_State, THE Encryption_Component SHALL remove the Master_Key from memory.
3. WHILE the Password_Manager is in the Locked_State, THE Password_Manager SHALL prevent access to all stored Credential entries.
4. WHILE the Password_Manager is in the Unlocked_State AND no user input is received for a configurable inactivity timeout with a default of 5 minutes (300 seconds), THE Password_Manager SHALL transition to the Locked_State.
5. WHEN the Password_Manager application is closed, THE Encryption_Component SHALL remove the Master_Key from memory.
6. IF the Password_Manager terminates unexpectedly through a catchable termination path while in the Unlocked_State, THEN THE Encryption_Component SHALL attempt to remove the Master_Key from memory before process termination completes.
7. WHERE the operating system terminates the Password_Manager process without allowing catchable termination handlers to run, THE Password_Manager SHALL rely on operating-system memory protections, and the removal of the Master_Key from memory is not guaranteed.

### Requirement 4: Adding a Credential

**User Story:** As a user, I want to add a credential, so that I can store the login details for a service.

#### Acceptance Criteria

1. WHILE the Password_Manager is in the Unlocked_State, THE Password_Manager SHALL allow the user to create a Credential containing a Service_Name of 1 to 100 characters, a username of 1 to 255 characters, a password of 1 to 255 characters, and an optional Service_Address of 0 to 2048 characters.
2. IF the user submits a Credential where the Service_Name is empty or contains only whitespace characters, THEN THE Password_Manager SHALL reject the Credential and display a message indicating that the Service_Name is required.
3. IF the user submits a Credential where the username is empty or contains only whitespace characters, THEN THE Password_Manager SHALL reject the Credential and display a message indicating that the username is required.
4. IF the user submits a Credential where the password is empty or contains only whitespace characters, THEN THE Password_Manager SHALL reject the Credential and display a message indicating that the password is required.
5. IF the user submits a Credential where the Service_Name exceeds 100 characters, the username exceeds 255 characters, the password exceeds 255 characters, or the Service_Address exceeds 2048 characters, THEN THE Password_Manager SHALL reject the Credential and display a message indicating which field exceeds its maximum length.
6. WHEN the user saves a valid Credential, THE Encryption_Component SHALL encrypt the Service_Name, username, and password, and, WHERE a Service_Address is provided, the Service_Address, using the Master_Key before the Credential is written to the Database.
7. WHEN the Credential has been successfully written to the Database, THE Password_Manager SHALL display a confirmation message indicating that the Credential was saved.
8. WHERE the user assigns a valid existing Category to a Credential, THE Password_Manager SHALL associate the Credential with the selected Category.

### Requirement 5: Viewing and Editing Credentials

**User Story:** As a user, I want to view and edit my stored credentials, so that I can retrieve and keep my login details current.

#### Acceptance Criteria

1. WHILE the Password_Manager is in the Unlocked_State, THE Password_Manager SHALL display the list of stored Credentials showing the Service_Name for each Credential.
2. WHEN the user selects a Credential, THE Encryption_Component SHALL decrypt the Credential using the Master_Key, and THE Password_Manager SHALL display the Service_Address, Service_Name, username, and password.
3. IF decryption of a selected Credential fails, THEN THE Password_Manager SHALL display an error indication that the Credential could not be decrypted, SHALL NOT display any decrypted field values, and SHALL retain the stored Credential unchanged.
4. WHEN the user saves an edited Credential, THE Encryption_Component SHALL encrypt the updated fields using the Master_Key before the Credential is written to the Database.
5. IF a user-editable field of a Credential being saved is empty or exceeds its maximum length, THEN THE Password_Manager SHALL reject the save, SHALL display an error indication identifying the invalid field, and SHALL retain the previously stored Credential unchanged.
6. WHEN the user confirms deletion of a Credential, THE Password_Manager SHALL remove the Credential from the Database and SHALL remove the Credential from the displayed list.
7. WHEN the user initiates deletion of a Credential, THE Password_Manager SHALL prompt for confirmation and SHALL retain the Credential in the Database until the user confirms the deletion.

### Requirement 6: Categorizing Credentials

**User Story:** As a user, I want to organize credentials into categories, so that I can find related credentials quickly.

#### Acceptance Criteria

1. WHILE the Password_Manager is in the Unlocked_State, WHEN the user submits a Category name containing 1 to 50 characters, THE Password_Manager SHALL create the Category and persist it in the Database.
2. IF the user submits a Category name that is empty or exceeds 50 characters, THEN THE Password_Manager SHALL reject the submission and display an error message indicating the required name length, and SHALL retain any existing Categories unchanged.
3. IF the user submits a Category name that matches an existing Category name using case-insensitive comparison, THEN THE Password_Manager SHALL reject the submission and display an error message indicating that the Category name already exists.
4. WHEN the user assigns a Credential to a Category, THE Password_Manager SHALL persist the association in the Database within 2 seconds.
5. WHEN the user selects a Category, THE Password_Manager SHALL display all Credentials associated with the selected Category within 2 seconds, and SHALL display an empty list indicator if no Credentials are associated with that Category.
6. WHEN the user deletes a Category that contains Credentials, THE Password_Manager SHALL remove the Category association from the affected Credentials and retain those Credentials in the Vault.

### Requirement 7: Encryption of Stored Data

**User Story:** As a user, I want my data stored with strong encryption, so that my credentials remain protected even if the database is accessed directly.

#### Acceptance Criteria

1. WHEN a Credential field value is written to the Database, THE Encryption_Component SHALL have encrypted the value using AES-256 in an authenticated mode.
2. WHEN the Encryption_Component performs an encryption operation, THE Encryption_Component SHALL generate a 96-bit initialization vector from a cryptographically secure random number generator, such that no initialization vector is reused under the same Master_Key across up to 2^32 encryption operations.
3. THE Encryption_Component SHALL derive the Master_Key using the PBKDF2 Key_Derivation_Function with HMAC-SHA256 and at least 600000 iterations, using a per-vault salt of at least 128 bits that is unique to the vault.
4. IF an authenticated-decryption operation fails its integrity check, THEN THE Encryption_Component SHALL report a decryption error indicating integrity verification failure, SHALL NOT return altered or plaintext data, and SHALL leave the stored value unchanged.
5. WHILE the Password_Manager is in the Locked_State, THE Database SHALL contain only encrypted representations of Credential field values with no plaintext Credential value present.
6. IF an attempt is made to write an unencrypted Credential field value to the Database, THEN THE Encryption_Component SHALL reject the write and report an error.

### Requirement 8: Master Password Change

**User Story:** As a user, I want to change my master password, so that I can maintain the security of my vault over time.

#### Acceptance Criteria

1. WHILE the Password_Manager is in the Unlocked_State, THE Password_Manager SHALL allow the user to initiate a Master_Password change.
2. WHEN the user initiates a Master_Password change, THE Password_Manager SHALL require re-entry of the current Master_Password, and IF the re-entered current Master_Password does not match the active Master_Password, THEN THE Password_Manager SHALL reject the change with an error indicating the current password is incorrect and retain the existing Master_Key and salt unchanged.
3. WHEN the user submits a new Master_Password, IF the new Master_Password does not satisfy the length requirement of 12 to 128 characters, THEN THE Password_Manager SHALL reject the change with an error indicating the requirement that was not met and retain the existing Master_Key and salt unchanged.
4. WHEN a valid new Master_Password is submitted, THE Encryption_Component SHALL derive a new Master_Key using a newly generated salt.
5. WHEN a new Master_Key is derived, THE Encryption_Component SHALL re-encrypt all stored Credentials with the new Master_Key as a single atomic operation.
6. WHEN the re-encryption of all Credentials completes successfully, THE Password_Manager SHALL update the stored salt and verification value in the Database, and after this update the previous Master_Password SHALL no longer unlock the vault.
7. IF the re-encryption of any Credential fails, THEN THE Password_Manager SHALL roll back all changes so that every Credential, the Master_Key, the salt, and the verification value remain identical to their values before the change was initiated, and SHALL report the failure with an error indicating the password change did not complete.

### Requirement 9: Database Connectivity

**User Story:** As a user, I want the application to connect to a PostgreSQL database, so that my encrypted vault is persisted reliably.

#### Acceptance Criteria

1. WHEN the Password_Manager is started, THE Password_Manager SHALL attempt to establish a connection to the configured PostgreSQL Database within 10 seconds.
2. WHEN a connection to the PostgreSQL Database is successfully established, THE Password_Manager SHALL indicate a ready-to-unlock state.
3. IF the connection to the Database cannot be established within 10 seconds, THEN THE Password_Manager SHALL display an error message indicating the connection failed and SHALL remain in the Locked_State.
4. IF the connection to the Database is lost after being established, THEN THE Password_Manager SHALL display an error message indicating the connection was lost, SHALL remove the Master_Key from memory if the vault is unlocked, and SHALL transition to the Locked_State regardless of the prior connected state.
5. WHILE the connection to the Database cannot be established, THE Password_Manager SHALL retry the connection up to 3 times with a fixed interval of 5 seconds between attempts before displaying the connection error message.
6. IF a Database write operation fails, THEN THE Password_Manager SHALL display an error message indicating the write failed, SHALL NOT indicate the operation succeeded, and SHALL preserve the prior persisted vault data unchanged.
