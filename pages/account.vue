<template>
  <section class="content">
    <!-- ================= PROFILE TAB ================= -->
    <div v-if="activeTab === 'profile'">
      <div v-if="isLoadingProfile" class="text-center my-5">
        <div class="spinner-border text-primary" role="status">
          <span class="visually-hidden">Loading...</span>
        </div>
        <p class="text-muted mt-2 mb-0">Loading your profile...</p>
      </div>

      <div v-else-if="profileError" class="alert alert-danger d-flex justify-content-between align-items-center">
        <span><i class="fas fa-exclamation-triangle me-2"></i>{{ profileError }}</span>
        <button type="button" class="btn btn-sm btn-outline-danger" @click="loadProfile">Retry</button>
      </div>

      <div v-else class="account-profile">
        <div v-if="serverOutdated" class="alert alert-danger py-2 small">
          <i class="fas fa-exclamation-triangle me-1"></i>
          The API is running an older version, so some details (such as your office assignment) may be missing or out of date. Restart the API, then reload this page.
        </div>

        <!-- A change request waiting for HR -->
        <div v-if="pendingRequest" class="alert alert-warning d-flex flex-wrap align-items-start justify-content-between gap-2 py-2">
          <div class="small">
            <div class="fw-semibold"><i class="fas fa-hourglass-half me-1"></i>Waiting for HR approval</div>
            <span v-for="(change, idx) in pendingRequest.changes" :key="change.field">
              {{ change.label }}: {{ change.newValue || '(blank)' }}<template v-if="idx < pendingRequest.changes.length - 1"> &middot; </template>
            </span>
          </div>
          <button
            type="button"
            class="btn btn-sm btn-outline-dark"
            :disabled="isSavingProfile || isCancellingRequest"
            @click="cancelChangeRequest"
          >
            Withdraw
          </button>
        </div>
        <div
          v-else-if="latestReview"
          class="alert py-2 small"
          :class="latestReview.status === 'Approved' ? 'alert-success' : 'alert-danger'"
        >
          <i class="fas me-1" :class="latestReview.status === 'Approved' ? 'fa-check-circle' : 'fa-times-circle'"></i>
          HR {{ latestReview.status === 'Approved' ? 'approved' : 'rejected' }} your changes to
          {{ latestReview.changes.map((c) => c.label).join(', ') }} on {{ formatDate(latestReview.reviewedAt) }}.
          <span v-if="latestReview.status === 'Rejected' && latestReview.reviewNote">Reason: {{ latestReview.reviewNote }}</span>
        </div>

        <div class="account-layout">
          <!-- Left: who you are, and the list of sections -->
          <aside class="account-side">
            <div class="account-identity">
              <div class="account-avatar">
                <img v-if="profileForm.avatarUrl" :src="apiAssetUrl(profileForm.avatarUrl)" alt="Profile picture" />
                <span v-else>{{ initials }}</span>
              </div>
              <div class="account-identity-name">{{ displayName }}</div>
              <div class="account-identity-meta">{{ savedValues.position || roleLabel }}</div>
              <div v-if="savedValues.office" class="account-identity-meta">{{ savedValues.office }}</div>

              <div class="account-photo-actions">
                <label class="btn btn-link btn-sm p-0" :class="{ disabled: isSavingProfile }" :title="`${avatarHint}. Resized to 256×256.`">
                  {{ profileForm.avatarUrl ? 'Change photo' : 'Add photo' }}
                  <input
                    ref="avatarInput"
                    type="file"
                    :accept="avatarAccept"
                    class="d-none"
                    :disabled="isSavingProfile"
                    @change="handleAvatarChange"
                  />
                </label>
                <template v-if="profileForm.avatarUrl">
                  <span class="text-muted">&middot;</span>
                  <button
                    type="button"
                    class="btn btn-link btn-sm p-0 text-secondary"
                    :disabled="isSavingProfile"
                    @click="profileForm.avatarUrl = ''"
                  >
                    Remove
                  </button>
                </template>
              </div>
              <div v-if="photoChanged" class="small text-warning-emphasis mt-1">Save to keep the new photo.</div>
            </div>

            <nav class="account-nav" aria-label="Profile sections">
              <button
                v-for="panel in profilePanels"
                :key="panel.id"
                type="button"
                class="account-nav-item"
                :class="{ active: panel.id === activePanelId }"
                :aria-current="panel.id === activePanelId ? 'true' : undefined"
                @click="activePanelId = panel.id"
              >
                <i :class="panel.icon" class="account-nav-icon" aria-hidden="true"></i>
                <span class="flex-grow-1">{{ panel.title }}</span>
                <span v-if="panelHasPending(panel)" class="account-nav-dot" title="Has a change waiting for HR"></span>
              </button>
            </nav>
          </aside>

          <!-- Right: the selected section -->
          <section v-if="activePanel" class="account-content">
            <header class="account-content-header">
              <h3 class="account-content-title">{{ activePanel.title }}</h3>
              <p v-if="activePanel.description" class="account-content-description">{{ activePanel.description }}</p>
            </header>

            <!-- Editable fields -->
            <form v-if="activePanel.kind === 'form'" novalidate @submit.prevent="saveProfile">
              <div v-if="profileFormError" class="alert alert-danger py-2 small">{{ profileFormError }}</div>

              <div class="row g-3">
                <div v-for="field in activePanel.fields" :key="field.key" :class="field.col || 'col-md-6'">
                  <label :for="`account-${field.key}`" class="form-label account-field-label">
                    {{ field.label }}
                    <i
                      v-if="needsApproval(field.key)"
                      class="fas fa-user-check approval-icon ms-1"
                      title="Changes to this field need HR approval"
                      aria-label="Needs HR approval"
                    ></i>
                  </label>
                  <select
                    v-if="field.options"
                    :id="`account-${field.key}`"
                    v-model.trim="profileForm[field.key]"
                    class="form-select"
                    :class="{ 'is-invalid': fieldInvalid(field) }"
                    :disabled="isSavingProfile || !isEditable(field.key)"
                  >
                    <option value="" :disabled="field.required">-- Select {{ field.label }} --</option>
                    <option
                      v-if="profileForm[field.key] && !field.options.includes(profileForm[field.key])"
                      :value="profileForm[field.key]"
                    >
                      {{ profileForm[field.key] }}
                    </option>
                    <option v-for="option in field.options" :key="option" :value="option">{{ option }}</option>
                  </select>
                  <input
                    v-else
                    :id="`account-${field.key}`"
                    v-model.trim="profileForm[field.key]"
                    :type="field.type || 'text'"
                    class="form-control"
                    :class="{ 'is-invalid': fieldInvalid(field) }"
                    :maxlength="field.max"
                    :autocomplete="field.autocomplete || 'off'"
                    :disabled="isSavingProfile || !isEditable(field.key)"
                  />
                  <div class="invalid-feedback">
                    {{ field.type === 'email' ? 'Enter a valid email address.' : `${field.label} is required.` }}
                  </div>
                  <div v-if="pendingValue(field.key) !== null" class="form-text text-warning-emphasis">
                    Waiting for HR: {{ pendingValue(field.key) || '(blank)' }}
                  </div>
                </div>
              </div>

              <footer class="account-content-footer">
                <span class="small text-muted">
                  <template v-if="activePanel.fields.some((f) => needsApproval(f.key))">
                    <i class="fas fa-user-check approval-icon me-1"></i>Needs HR approval. Other fields save right away.
                  </template>
                </span>
                <button type="submit" class="btn btn-primary" :disabled="isSavingProfile">
                  <span v-if="isSavingProfile" class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>
                  Save Changes
                </button>
              </footer>
            </form>

            <!-- Read-only details set by HR -->
            <template v-else-if="activePanel.kind === 'info'">
              <div v-for="group in activePanel.groups" :key="group.heading || 'details'" class="info-group">
                <h4 v-if="group.heading" class="info-group-heading">{{ group.heading }}</h4>
                <dl class="info-list">
                  <div v-for="item in group.items" :key="item.label" class="info-row">
                    <dt>{{ item.label }}</dt>
                    <dd :class="{ 'text-muted': isBlank(item.value) }">
                      <template v-if="item.badges">
                        <span v-for="badge in item.badges" :key="badge.text" class="badge me-1" :class="badge.class">{{ badge.text }}</span>
                      </template>
                      <template v-else>{{ isBlank(item.value) ? 'Not set' : item.value }}</template>
                    </dd>
                  </div>
                </dl>
              </div>
            </template>

            <!-- Requirements checklist -->
            <template v-else-if="activePanel.kind === 'requirements'">
              <p class="small text-muted mb-2">
                {{ requirementsProvided }} of {{ REQUIREMENT_LABELS.length }} documents received by HR.
              </p>
              <ul class="info-list requirement-list">
                <li v-for="(label, idx) in REQUIREMENT_LABELS" :key="label" class="info-row requirement-row">
                  <span class="d-flex align-items-start gap-2">
                    <i
                      class="fas mt-1"
                      :class="internRecord.requirements?.[idx] ? 'fa-check-circle text-success' : 'fa-circle text-black-50 opacity-25'"
                      aria-hidden="true"
                    ></i>
                    <span class="text-dark">{{ label }}</span>
                  </span>
                  <span class="small" :class="internRecord.requirements?.[idx] ? 'text-success' : 'text-muted'">
                    {{ internRecord.requirements?.[idx] ? 'Received' : 'Missing' }}
                  </span>
                </li>
              </ul>
            </template>
          </section>
        </div>
      </div>
    </div>

    <!-- ================= SECURITY TAB ================= -->
    <div v-else-if="activeTab === 'security'">
      <div class="row justify-content-center">
        <div class="col-lg-7 col-xl-6">
          <div class="card shadow-sm">
            <div class="card-header">
              <h3 class="card-title mb-0">Change Password</h3>
            </div>
            <div class="card-body">
              <p class="text-muted small mb-3">
                Change your password here, or use Forgot Password on the sign-in page. HR cannot set it for you.
                Use at least 8 characters and include a number.
              </p>

              <div v-if="passwordError" class="alert alert-danger py-2">{{ passwordError }}</div>
              <div v-if="passwordSuccess" class="alert alert-success py-2">{{ passwordSuccess }}</div>

              <form novalidate @submit.prevent="submitPasswordChange">
                <div class="mb-3">
                  <label for="currentPassword" class="form-label fw-semibold">Current Password</label>
                  <input
                    id="currentPassword"
                    v-model="passwordForm.currentPassword"
                    :type="showPasswords ? 'text' : 'password'"
                    class="form-control"
                    :class="{ 'is-invalid': passwordSubmitted && !passwordForm.currentPassword }"
                    autocomplete="current-password"
                    :disabled="isSavingPassword"
                  />
                  <div class="invalid-feedback">Current password is required.</div>
                </div>

                <div class="mb-3">
                  <label for="newPassword" class="form-label fw-semibold">New Password</label>
                  <input
                    id="newPassword"
                    v-model="passwordForm.newPassword"
                    :type="showPasswords ? 'text' : 'password'"
                    class="form-control"
                    :class="{ 'is-invalid': newPasswordInvalid }"
                    autocomplete="new-password"
                    :disabled="isSavingPassword"
                  />
                  <div class="invalid-feedback">
                    New password must be at least 8 characters and include a number.
                  </div>
                </div>

                <div class="mb-3">
                  <label for="confirmPassword" class="form-label fw-semibold">Confirm New Password</label>
                  <input
                    id="confirmPassword"
                    v-model="passwordForm.confirmPassword"
                    :type="showPasswords ? 'text' : 'password'"
                    class="form-control"
                    :class="{ 'is-invalid': confirmPasswordInvalid }"
                    autocomplete="new-password"
                    :disabled="isSavingPassword"
                  />
                  <div class="invalid-feedback">Passwords do not match.</div>
                </div>

                <div class="form-check mb-3">
                  <input
                    id="showPasswords"
                    v-model="showPasswords"
                    type="checkbox"
                    class="form-check-input"
                  />
                  <label class="form-check-label" for="showPasswords">Show passwords</label>
                </div>

                <button type="submit" class="btn btn-primary" :disabled="isSavingPassword">
                  <span
                    v-if="isSavingPassword"
                    class="spinner-border spinner-border-sm me-1"
                    aria-hidden="true"
                  ></span>
                  Update Password
                </button>
              </form>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- ================= USER MANAGEMENT TAB (ADMIN ONLY) ================= -->
    <div v-else-if="activeTab === 'users' && isAdmin">
      <div class="card shadow-sm">
        <div class="card-header">
          <div class="d-flex flex-wrap justify-content-between align-items-center gap-2">
            <h3 class="card-title mb-0">User Management</h3>
            <button
              type="button"
              class="btn btn-primary btn-sm"
              :disabled="isLoadingUsers"
              @click="openCreateUser"
            >
              <i class="fas fa-plus me-1"></i> Add User
            </button>
          </div>
        </div>

        <div class="card-body">
          <div class="row g-2 mb-3">
            <div class="col-md-6">
              <input
                v-model.trim="userSearch"
                type="search"
                class="form-control"
                placeholder="Search name, email, or office"
                aria-label="Search users"
              />
            </div>
            <div class="col-md-3">
              <select v-model="userRoleFilter" class="form-select" aria-label="Filter by role">
                <option value="all">All roles</option>
                <option v-for="role in roleOptions" :key="role" :value="role">{{ role }}</option>
              </select>
            </div>
            <div class="col-md-3 d-flex align-items-center justify-content-md-end">
              <span class="text-muted small">{{ usersTotal }} user(s)</span>
            </div>
          </div>

          <div v-if="isLoadingUsers && !usersLoaded" class="text-center my-4">
            <div class="spinner-border text-primary" role="status">
              <span class="visually-hidden">Loading...</span>
            </div>
            <p class="text-muted mt-2 mb-0">Loading users...</p>
          </div>

          <div v-else-if="usersError" class="alert alert-danger d-flex justify-content-between align-items-center">
            <span><i class="fas fa-exclamation-triangle me-2"></i>{{ usersError }}</span>
            <button type="button" class="btn btn-sm btn-outline-danger" @click="loadUsers">Retry</button>
          </div>

          <div v-else class="table-responsive">
            <table class="table table-hover ojt-table">
              <thead>
                <tr>
                  <th scope="col" class="text-center" style="width: 60px;">#</th>
                  <th scope="col">Name</th>
                  <th scope="col">Email</th>
                  <th scope="col">Status</th>
                  <th scope="col">Role</th>
                  <th scope="col">Office / Position</th>
                  <th scope="col" style="width: 130px;">Created</th>
                  <th scope="col" class="text-center" style="width: 150px;">Actions</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(user, index) in users" :key="user.id">
                  <td class="text-center text-dark">{{ (usersPage - 1) * usersPageSize + index + 1 }}</td>
                  <td>
                    <div class="d-flex align-items-center gap-2">
                      <span class="user-avatar">
                        <img v-if="user.avatarUrl" :src="apiAssetUrl(user.avatarUrl)" alt="" />
                        <template v-else>{{ initialsFor(user) }}</template>
                      </span>
                      <span class="fw-semibold text-dark">{{ user.fullName || '-' }}</span>
                    </div>
                  </td>
                  <td class="text-dark">{{ user.email }}</td>
                  <td>
                    <span
                      class="badge"
                      :class="user.emailConfirmed ? 'text-bg-success' : 'text-bg-danger'"
                      :title="user.emailConfirmed ? 'The user verified this email address.' : 'The user has not opened the verification link yet.'"
                    >
                      {{ user.emailConfirmed ? 'Verified' : 'Unverified' }}
                    </span>
                    <span
                      v-if="user.isApproved === false"
                      class="badge text-bg-warning ms-1"
                      title="Self-registered account. HR must approve it before it can sign in."
                    >
                      Pending HR approval
                    </span>
                    <span
                      v-if="user.isLocked"
                      class="badge text-bg-dark ms-1"
                      :title="lockTitle(user)"
                    >
                      <i class="fas fa-lock me-1"></i>Locked
                    </span>
                    <span
                      v-else-if="user.failedSignInAttempts > 0"
                      class="badge text-bg-light text-dark border ms-1"
                      :title="`Failed sign-ins since the last successful one. The account locks at ${MAX_FAILED_SIGN_INS}.`"
                    >
                      {{ user.failedSignInAttempts }}/{{ MAX_FAILED_SIGN_INS }} failed sign-ins
                    </span>
                    <div v-if="user.isLocked && user.lockReason" class="small text-muted mt-1 user-lock-reason">
                      {{ user.lockReason }}
                    </div>
                  </td>
                  <td>
                    <span
                      v-for="role in user.roles"
                      :key="role"
                      class="badge me-1"
                      :class="roleBadgeClass(role)"
                    >
                      {{ role }}
                    </span>
                    <span v-if="!user.roles?.length" class="text-muted small">None</span>
                  </td>
                  <td class="text-dark">
                    {{ user.office || '-' }}
                    <div v-if="user.position" class="small text-muted">{{ user.position }}</div>
                  </td>
                  <td class="text-muted small">{{ formatDate(user.createdAt) }}</td>
                  <td class="text-center text-nowrap">
                    <button
                      v-if="user.isApproved === false"
                      type="button"
                      class="btn btn-sm btn-outline-success me-1"
                      title="Approve this account (the user must also verify their email)"
                      :disabled="isSavingUser || approvingUserId === user.id"
                      @click="approveUser(user)"
                    >
                      <i class="fas fa-check"></i>
                    </button>
                    <button
                      type="button"
                      class="btn btn-sm btn-outline-primary"
                      title="Edit user"
                      :disabled="isSavingUser"
                      @click="openEditUser(user)"
                    >
                      <i class="fas fa-pen"></i>
                    </button>
                    <button
                      type="button"
                      class="btn btn-sm btn-outline-secondary ms-1"
                      :title="user.isLocked ? 'Unlock the account before sending a reset link' : 'Email a password reset link'"
                      :disabled="isSavingUser || user.isLocked || resettingUserId === user.id"
                      @click="sendPasswordReset(user)"
                    >
                      <i class="fas fa-key"></i>
                    </button>
                    <button
                      v-if="user.isLocked"
                      type="button"
                      class="btn btn-sm btn-outline-success ms-1"
                      title="Unlock this account"
                      :disabled="isSavingUser || lockingUserId === user.id"
                      @click="unlockUser(user)"
                    >
                      <i class="fas fa-lock-open"></i>
                    </button>
                    <button
                      v-else
                      type="button"
                      class="btn btn-sm btn-outline-danger ms-1"
                      :title="isCurrentUser(user) ? 'You cannot lock your own account' : 'Lock this account'"
                      :disabled="isSavingUser || isCurrentUser(user) || lockingUserId === user.id"
                      @click="openLockUser(user)"
                    >
                      <i class="fas fa-lock"></i>
                    </button>
                  </td>
                </tr>
                <tr v-if="users.length === 0">
                  <td colspan="8" class="text-center text-muted py-4">
                    No users match your filters.
                  </td>
                </tr>
              </tbody>
            </table>
            <TablePager :page="usersPage" :page-size="usersPageSize" :total="usersTotal"
                        :total-pages="usersTotalPages" :disabled="isLoadingUsers" @change="goToUsersPage" />
          </div>
        </div>
      </div>
    </div>

    <!-- ================= PROFILE CHANGE REQUESTS (ADMIN ONLY) ================= -->
    <div v-else-if="activeTab === 'changes' && isAdmin">
      <div class="card shadow-sm">
        <div class="card-header">
          <h3 class="card-title mb-0">Profile Change Requests</h3>
        </div>

        <div class="card-body">
          <p class="text-muted small">
            Supervisors and interns cannot change their name, email, office, position or school details on their own.
            Their changes wait here until you approve them. Approving updates the account, the intern record and the
            linked signatory.
          </p>

          <div class="row g-2 mb-3">
            <div class="col-md-6">
              <input
                v-model.trim="changeSearch"
                type="search"
                class="form-control"
                placeholder="Search name or email"
                aria-label="Search change requests"
              />
            </div>
            <div class="col-md-3">
              <select v-model="changeStatusFilter" class="form-select" aria-label="Filter by status">
                <option value="Pending">Pending</option>
                <option value="Approved">Approved</option>
                <option value="Rejected">Rejected</option>
                <option value="Cancelled">Withdrawn / replaced</option>
                <option value="all">All</option>
              </select>
            </div>
            <div class="col-md-3 d-flex align-items-center justify-content-md-end">
              <span class="text-muted small">{{ changesTotal }} request(s)</span>
            </div>
          </div>

          <div v-if="isLoadingChanges && !changesLoaded" class="text-center my-4">
            <div class="spinner-border text-primary" role="status">
              <span class="visually-hidden">Loading...</span>
            </div>
          </div>

          <div v-else-if="changesError" class="alert alert-danger d-flex justify-content-between align-items-center">
            <span><i class="fas fa-exclamation-triangle me-2"></i>{{ changesError }}</span>
            <button type="button" class="btn btn-sm btn-outline-danger" @click="loadChanges">Retry</button>
          </div>

          <div v-else class="table-responsive">
            <table class="table table-hover ojt-table align-middle">
              <thead>
                <tr>
                  <th scope="col" class="text-center" style="width: 60px;">#</th>
                  <th scope="col">Requested By</th>
                  <th scope="col">Changes</th>
                  <th scope="col" style="width: 160px;">Requested</th>
                  <th scope="col" style="width: 200px;">Status</th>
                  <th scope="col" class="text-center" style="width: 110px;">Actions</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="(request, index) in changeRequests" :key="request.id">
                  <td class="text-center text-dark">{{ (changesPage - 1) * changesPageSize + index + 1 }}</td>
                  <td>
                    <div class="fw-semibold text-dark">{{ request.userName }}</div>
                    <div class="text-muted small">{{ request.userEmail }}</div>
                    <span class="badge mt-1" :class="roleBadgeClass(request.role)">{{ request.role }}</span>
                  </td>
                  <td>
                    <ul class="list-unstyled mb-0 small change-list">
                      <li v-for="change in request.changes" :key="change.field">
                        <span class="fw-semibold text-dark">{{ change.label }}:</span>
                        <span class="text-muted text-decoration-line-through">{{ change.oldValue || '(blank)' }}</span>
                        <i class="fas fa-arrow-right mx-1 text-muted"></i>
                        <span class="text-dark">{{ change.newValue || '(blank)' }}</span>
                      </li>
                    </ul>
                  </td>
                  <td class="text-muted small">{{ formatDateTime(request.requestedAt) }}</td>
                  <td>
                    <span class="badge" :class="changeStatusClass(request.status)">
                      {{ request.status === 'Cancelled' ? 'Withdrawn' : request.status }}
                    </span>
                    <div v-if="request.reviewedAt" class="small text-muted mt-1">
                      {{ request.reviewedByName ? `${request.reviewedByName}, ` : '' }}{{ formatDateTime(request.reviewedAt) }}
                    </div>
                    <div v-if="request.reviewNote" class="small text-muted user-lock-reason">{{ request.reviewNote }}</div>
                  </td>
                  <td class="text-center text-nowrap">
                    <template v-if="request.status === 'Pending'">
                      <button
                        type="button"
                        class="btn btn-sm btn-outline-success"
                        title="Approve and apply these changes"
                        :disabled="Boolean(reviewingChangeId)"
                        @click="approveChange(request)"
                      >
                        <i class="fas fa-check"></i>
                      </button>
                      <button
                        type="button"
                        class="btn btn-sm btn-outline-danger ms-1"
                        title="Reject these changes"
                        :disabled="Boolean(reviewingChangeId)"
                        @click="openRejectChange(request)"
                      >
                        <i class="fas fa-times"></i>
                      </button>
                    </template>
                    <span v-else class="text-muted small">-</span>
                  </td>
                </tr>
                <tr v-if="changeRequests.length === 0">
                  <td colspan="6" class="text-center text-muted py-4">No change requests match your filters.</td>
                </tr>
              </tbody>
            </table>
            <TablePager :page="changesPage" :page-size="changesPageSize" :total="changesTotal"
                        :total-pages="changesTotalPages" :disabled="isLoadingChanges" @change="goToChangesPage" />
          </div>
        </div>
      </div>
    </div>

    <!-- Reject change request modal -->
    <div
      ref="rejectModalEl"
      id="accountRejectChangeModal"
      class="modal fade"
      tabindex="-1"
      aria-labelledby="accountRejectChangeModalLabel"
      aria-hidden="true"
    >
      <div class="modal-dialog modal-dialog-centered">
        <div class="modal-content">
          <form novalidate @submit.prevent="confirmRejectChange">
            <div class="modal-header">
              <h5 id="accountRejectChangeModalLabel" class="modal-title">Reject Profile Change</h5>
              <button
                type="button"
                class="btn-close"
                aria-label="Close"
                :disabled="Boolean(reviewingChangeId)"
                @click="closeRejectModal"
              ></button>
            </div>
            <div class="modal-body">
              <p class="mb-3">
                The changes asked for by <strong>{{ rejectTarget?.userName }}</strong> will not be applied.
                They are notified with your reason.
              </p>
              <div v-if="rejectFormError" class="alert alert-danger py-2">{{ rejectFormError }}</div>
              <label for="rejectReason" class="form-label fw-semibold">Reason</label>
              <textarea
                id="rejectReason"
                v-model="rejectReason"
                class="form-control"
                :class="{ 'is-invalid': rejectSubmitted && rejectReason.trim().length < 3 }"
                rows="3"
                maxlength="500"
                :disabled="Boolean(reviewingChangeId)"
                placeholder="For example: The name does not match the school records."
              ></textarea>
              <div class="invalid-feedback">Enter a reason (at least 3 characters).</div>
            </div>
            <div class="modal-footer">
              <button type="submit" class="btn btn-danger" :disabled="Boolean(reviewingChangeId)">
                <span v-if="reviewingChangeId" class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>
                Reject
              </button>
              <button
                type="button"
                class="btn btn-outline-secondary"
                :disabled="Boolean(reviewingChangeId)"
                @click="closeRejectModal"
              >
                Cancel
              </button>
            </div>
          </form>
        </div>
      </div>
    </div>

    <!-- Add / Edit user modal -->
    <div
      ref="userModalEl"
      id="accountUserModal"
      class="modal fade"
      tabindex="-1"
      aria-labelledby="accountUserModalLabel"
      aria-hidden="true"
    >
      <div class="modal-dialog modal-dialog-centered modal-lg">
        <div class="modal-content">
          <form novalidate @submit.prevent="saveUser">
            <div class="modal-header">
              <h5 id="accountUserModalLabel" class="modal-title">
                {{ isEditingUser ? 'Edit User' : 'Add User' }}
              </h5>
              <button
                type="button"
                class="btn-close"
                aria-label="Close"
                :disabled="isSavingUser"
                @click="closeUserModal"
              ></button>
            </div>

            <div class="modal-body">
              <div v-if="userFormError" class="alert alert-danger py-2">{{ userFormError }}</div>

              <div v-if="!isEditingUser" class="mb-3">
                <label for="userLinkPerson" class="form-label fw-semibold">Link Existing Intern or Signatory</label>
                <select
                  id="userLinkPerson"
                  v-model="selectedPerson"
                  class="form-select"
                  :disabled="isSavingUser"
                  @change="applySelectedPerson"
                >
                  <option value="">— Select an existing record (optional) —</option>
                  <option v-for="person in availablePeople" :key="`${person.source}-${person.id}`" :value="`${person.source}-${person.id}`">
                    [{{ person.source }}] {{ person.fullName }} — {{ person.email }}
                  </option>
                </select>
                <div class="form-text">Records without a user account yet are listed here.</div>
              </div>

              <div class="row g-3">
                <div class="col-md-6">
                  <label for="userFirstName" class="form-label fw-semibold">First Name</label>
                  <input
                    id="userFirstName"
                    v-model.trim="userForm.firstName"
                    type="text"
                    class="form-control"
                    :class="{ 'is-invalid': userSubmitted && !userForm.firstName }"
                    maxlength="50"
                    :disabled="isSavingUser"
                  />
                  <div class="invalid-feedback">First name is required.</div>
                </div>

                <div class="col-md-6">
                  <label for="userLastName" class="form-label fw-semibold">Last Name</label>
                  <input
                    id="userLastName"
                    v-model.trim="userForm.lastName"
                    type="text"
                    class="form-control"
                    :class="{ 'is-invalid': userSubmitted && !userForm.lastName }"
                    maxlength="50"
                    :disabled="isSavingUser"
                  />
                  <div class="invalid-feedback">Last name is required.</div>
                </div>

                <div class="col-md-6">
                  <label for="userEmail" class="form-label fw-semibold">Email</label>
                  <input
                    id="userEmail"
                    v-model.trim="userForm.email"
                    type="email"
                    class="form-control"
                    :class="{ 'is-invalid': userSubmitted && !isValidEmail(userForm.email) }"
                    maxlength="256"
                    :disabled="isSavingUser"
                  />
                  <div class="invalid-feedback">Enter a valid email address.</div>
                </div>

                <div class="col-md-6">
                  <label for="userOffice" class="form-label fw-semibold">Office</label>
                  <select
                    id="userOffice"
                    v-model.trim="userForm.office"
                    class="form-select"
                    :class="{ 'is-invalid': userSubmitted && !userForm.office }"
                    required
                    :disabled="isSavingUser"
                  >
                    <option value="" disabled>-- Select Office --</option>
                    <option v-if="userForm.office && !officeOptions.includes(userForm.office)" :value="userForm.office">
                      {{ userForm.office }}
                    </option>
                    <option v-for="office in officeOptions" :key="office" :value="office">
                      {{ office }}
                    </option>
                  </select>
                  <div class="invalid-feedback">Please select an office.</div>
                </div>

                <div v-if="userForm.role !== 'Intern'" class="col-md-6">
                  <label for="userPosition" class="form-label fw-semibold">Position</label>
                  <input
                    id="userPosition"
                    v-model.trim="userForm.position"
                    type="text"
                    class="form-control"
                    :class="{ 'is-invalid': userSubmitted && !userForm.position }"
                    maxlength="150"
                    placeholder="For example: Division Chief"
                    :disabled="isSavingUser"
                  />
                  <div class="invalid-feedback">Position is required for Supervisors and HR Admins.</div>
                </div>

                <div class="col-md-6">
                  <label for="userRole" class="form-label fw-semibold">Role</label>
                  <select
                    id="userRole"
                    v-model="userForm.role"
                    class="form-select"
                    :disabled="isSavingUser"
                  >
                    <option v-for="role in roleOptions" :key="role" :value="role">{{ role }}</option>
                  </select>
                </div>

                <div class="col-12">
                  <p class="form-text mb-0">
                    Passwords are not set here. A temporary password is emailed when an account is created.
                    Use the key button on a user to email a reset link. The user can also use Forgot Password or Account &gt; Security.
                  </p>
                </div>
              </div>
            </div>

            <div class="modal-footer">
              <button type="submit" class="btn btn-primary" :disabled="isSavingUser">
                <span
                  v-if="isSavingUser"
                  class="spinner-border spinner-border-sm me-1"
                  aria-hidden="true"
                ></span>
                {{ isEditingUser ? 'Save Changes' : 'Create User' }}
              </button>
              <button
                type="button"
                class="btn btn-outline-secondary"
                :disabled="isSavingUser"
                @click="closeUserModal"
              >
                Cancel
              </button>
            </div>
          </form>
        </div>
      </div>
    </div>

    <!-- Lock account modal -->
    <div
      ref="lockModalEl"
      id="accountLockModal"
      class="modal fade"
      tabindex="-1"
      aria-labelledby="accountLockModalLabel"
      aria-hidden="true"
    >
      <div class="modal-dialog modal-dialog-centered">
        <div class="modal-content">
          <form novalidate @submit.prevent="confirmLockUser">
            <div class="modal-header">
              <h5 id="accountLockModalLabel" class="modal-title">Lock Account</h5>
              <button
                type="button"
                class="btn-close"
                aria-label="Close"
                :disabled="Boolean(lockingUserId)"
                @click="closeLockModal"
              ></button>
            </div>
            <div class="modal-body">
              <p class="mb-3">
                <strong>{{ lockTarget?.fullName || lockTarget?.email }}</strong> will not be able to sign in, and any open
                session ends on its next action. They will be told to contact an administrator.
              </p>
              <div v-if="lockFormError" class="alert alert-danger py-2">{{ lockFormError }}</div>
              <label for="lockReason" class="form-label fw-semibold">Reason</label>
              <textarea
                id="lockReason"
                v-model="lockReason"
                class="form-control"
                :class="{ 'is-invalid': lockSubmitted && lockReason.trim().length < 3 }"
                rows="3"
                maxlength="500"
                :disabled="Boolean(lockingUserId)"
                placeholder="For example: Left the agency, or suspected unauthorized access."
              ></textarea>
              <div class="invalid-feedback">Enter a reason (at least 3 characters).</div>
              <div class="form-text">The user sees this reason if they are signed in when the lock takes effect.</div>
            </div>
            <div class="modal-footer">
              <button type="submit" class="btn btn-danger" :disabled="Boolean(lockingUserId)">
                <span v-if="lockingUserId" class="spinner-border spinner-border-sm me-1" aria-hidden="true"></span>
                Lock Account
              </button>
              <button
                type="button"
                class="btn btn-outline-secondary"
                :disabled="Boolean(lockingUserId)"
                @click="closeLockModal"
              >
                Cancel
              </button>
            </div>
          </form>
        </div>
      </div>
    </div>

    <!-- Notification toast -->
    <div class="toast-container position-fixed top-0 end-0 p-3">
      <div
        id="accountToast"
        class="toast align-items-center text-bg-success border-0"
        role="alert"
        aria-live="assertive"
        aria-atomic="true"
      >
        <div class="d-flex">
          <div class="toast-body">{{ notification.message }}</div>
          <button
            type="button"
            class="btn-close btn-close-white me-2 m-auto"
            aria-label="Close"
            @click="hideToast"
          ></button>
        </div>
      </div>
    </div>
  </section>
</template>

<script setup>
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { Modal, Toast } from 'bootstrap'
/* Same shared office list that feeds the Signatories module dropdown. */
import officesData from '../assets/json/offices.json'
import {
  accountAPI,
  adminUsersAPI,
  apiAssetUrl,
  currentUser,
  getApiErrorMessage,
  isHRAdmin,
  profileChangesAPI,
  saveProfile as persistProfile
} from '@/services/api'
import {
  acceptAttribute,
  DEFAULT_UPLOAD_POLICY,
  describeUploadRule,
  loadUploadPolicy,
  validateUploadFiles
} from '@/utils/uploads'
import { usePagedList } from '@/utils/paging'
import TablePager from '@/components/TablePager.vue'
import { REQUIREMENT_LABELS } from '@/utils/requirements'

/* Must match AccountLockService.MaxFailedSignInAttempts in the API. */
const MAX_FAILED_SIGN_INS = 5

const roleOptions = ['HRAdmin', 'Supervisor', 'Intern']
const officeOptions = [
  ...new Set((officesData.offices || []).map((office) => office.name).filter(Boolean))
]
const isAdmin = ref(isHRAdmin())

/* Which account view is showing. The left sidebar drives this through the
   URL hash (#security / #users), so a direct link or refresh keeps the view. */
function tabFromHash() {
  const tab = window.location.hash.replace('#', '').toLowerCase()
  if (tab === 'security') return 'security'
  if (tab === 'users' && isAdmin.value) return 'users'
  if (tab === 'changes' && isAdmin.value) return 'changes'
  return 'profile'
}

const activeTab = ref(tabFromHash())

/* ---- Toast ---- */
const toastEl = ref(null)
let toast = null
const notification = reactive({ message: '', variant: 'success' })
const notificationTimeout = ref(null)

function showToast(message, variant = 'success') {
  notification.message = message
  notification.variant = variant

  const element = toastEl.value
  element.classList.remove('text-bg-success', 'text-bg-danger', 'text-bg-warning')
  element.classList.add(`text-bg-${variant}`)

  toast.show()

  window.clearTimeout(notificationTimeout.value)
  notificationTimeout.value = window.setTimeout(() => toast.hide(), 4000)
}

function hideToast() {
  toast.hide()
}

function removeModalBackdrops() {
  if (typeof document === 'undefined') return
  document.querySelectorAll?.('.modal-backdrop')?.forEach?.(el => el.remove?.())
  document.body?.classList?.remove('modal-open')
  document.body.style.overflow = ''
  document.body.style.paddingRight = ''
}

/* ---- Shared helpers ---- */
function isValidEmail(value) {
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test((value || '').trim())
}

function formatDate(value) {
  if (!value) return '-'
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return '-'
  return parsed.toLocaleDateString(undefined, {
    year: 'numeric',
    month: 'short',
    day: '2-digit'
  })
}

function roleBadgeClass(role) {
  if (role === 'HRAdmin') return 'text-bg-warning'
  if (role === 'Supervisor') return 'text-bg-info'
  return 'text-bg-secondary'
}

function initialsFor(user) {
  const first = (user.firstName || user.fullName || '').trim().charAt(0)
  const last = (user.lastName || '').trim().charAt(0)
  return `${first}${last}`.toUpperCase() || '?'
}

function formatDateTime(value) {
  if (!value) return '-'
  const parsed = new Date(value)
  if (Number.isNaN(parsed.getTime())) return '-'
  return parsed.toLocaleString(undefined, {
    year: 'numeric',
    month: 'short',
    day: '2-digit',
    hour: 'numeric',
    minute: '2-digit'
  })
}

/* ============================================================
   PROFILE
   ============================================================ */
const isLoadingProfile = ref(false)
const profileError = ref('')
const isSavingProfile = ref(false)
const isCancellingRequest = ref(false)
const profileFormError = ref('')
const profileSubmitted = ref(false)
const profileRoles = ref([])
const profileCreatedAt = ref('')
const avatarInput = ref(null)

/* Field keys match ProfileFields in the API (Services/AccountProfileService.cs). */
const PROFILE_FIELD_KEYS = [
  'firstName', 'middleName', 'lastName', 'suffix', 'email', 'office', 'position',
  'contactNumber', 'houseAddress', 'schoolName', 'educationLevel', 'program', 'coordName',
  'guardianName', 'guardianContact'
]

const profileForm = reactive({
  ...Object.fromEntries(PROFILE_FIELD_KEYS.map((key) => [key, ''])),
  avatarUrl: ''
})

/* Values as saved on the server (the form holds the edits). */
const savedValues = ref({})
const editableFields = ref([])
const approvalFields = ref([])
const internRecord = ref(null)
const schoolOptions = ref([])
const pendingRequest = ref(null)
const latestReview = ref(null)

const signatoryRecord = ref(null)
const savedAvatarUrl = ref('')
const accountStatus = reactive({ emailConfirmed: true, isApproved: true })
/* An API started before Account settings were extended returns no field values. */
const serverOutdated = ref(false)
/* Must match AccountProfile.CurrentVersion in the API. */
const PROFILE_VERSION = 3

function isBlank(value) {
  return value == null || value === '' || value === '-'
}

function yesNo(value) {
  return value ? 'Yes' : 'No'
}

const requirementsProvided = computed(() =>
  (internRecord.value?.requirements || []).filter(Boolean).length
)

/* "First Middle Last Suffix" for the side card. */
const displayName = computed(() => {
  const v = savedValues.value
  return [v.firstName, v.middleName, v.lastName, v.suffix].filter(Boolean).join(' ') || '-'
})

const roleLabel = computed(() => {
  const roles = profileRoles.value
  if (roles.includes('HRAdmin')) return 'HR Admin'
  if (roles.includes('Supervisor')) return 'Supervisor'
  return roles.includes('Intern') ? 'Intern' : ''
})

/* The photo is only saved with the form. */
const photoChanged = computed(() => (profileForm.avatarUrl || '') !== (savedAvatarUrl.value || ''))

const isInternProfile = computed(() => editableFields.value.includes('contactNumber'))
const isStaffProfile = computed(() => editableFields.value.includes('position'))

function field(key, label, options = {}) {
  return { key, label, ...options }
}

function statusBadge(ok, yes, no, noClass = 'text-bg-warning') {
  return { text: ok ? yes : no, class: ok ? 'text-bg-success' : noClass }
}

/*
 * The page shows one panel at a time, picked from the list on the left.
 * kind: 'form' (editable fields), 'info' (read-only, set by HR) or 'requirements'.
 * Interns see everything they filled in as applicants plus their hiring details.
 */
const profilePanels = computed(() => {
  const intern = isInternProfile.value
  const record = internRecord.value
  const panels = []

  panels.push({
    id: 'personal',
    kind: 'form',
    title: 'Personal Details',
    icon: 'far fa-user',
    description: intern
      ? 'Your name, email and contact details, as on your application.'
      : 'Your name and email as they appear on records and documents.',
    fields: [
      field('firstName', 'First Name', { required: true, max: 50, autocomplete: 'given-name', col: intern ? 'col-md-6 col-xl-3' : 'col-md-6' }),
      intern && field('middleName', 'Middle Name', { max: 100, autocomplete: 'additional-name', col: 'col-md-6 col-xl-3' }),
      field('lastName', 'Last Name', { required: true, max: 50, autocomplete: 'family-name', col: intern ? 'col-md-6 col-xl-3' : 'col-md-6' }),
      intern && field('suffix', 'Suffix', { max: 10, col: 'col-md-6 col-xl-3' }),
      field('email', 'Email', { type: 'email', required: true, max: 200, autocomplete: 'email', col: intern ? 'col-md-6' : 'col-12' }),
      intern && field('contactNumber', 'Contact Number', { type: 'tel', max: 50, autocomplete: 'tel' }),
      intern && field('houseAddress', 'House Address', { max: 300, autocomplete: 'street-address', col: 'col-12' })
    ].filter(Boolean)
  })

  if (isStaffProfile.value) {
    panels.push({
      id: 'work',
      kind: 'form',
      title: 'Work Assignment',
      icon: 'fas fa-briefcase',
      description: 'Where you work and your job title.',
      fields: [
        field('office', 'Office', { required: true, options: officeOptions, col: 'col-12' }),
        field('position', 'Position', { required: true, max: 150, autocomplete: 'organization-title', col: 'col-12' })
      ]
    })
  }

  if (intern) {
    panels.push(
      {
        id: 'school',
        kind: 'form',
        title: 'School',
        icon: 'fas fa-graduation-cap',
        description: 'The school you are enrolled in for this OJT.',
        fields: [
          field('schoolName', 'School', { options: schoolOptions.value, col: 'col-12' }),
          field('educationLevel', 'Course / Strand', { max: 100 }),
          field('program', 'Program', { max: 200 }),
          field('coordName', 'School Coordinator', { max: 200, col: 'col-12' })
        ]
      },
      {
        id: 'guardian',
        kind: 'form',
        title: 'Parent / Guardian',
        icon: 'fas fa-user-shield',
        description: 'Who to contact in an emergency.',
        fields: [
          field('guardianName', 'Guardian Name', { max: 200 }),
          field('guardianContact', 'Guardian Contact', { type: 'tel', max: 50 })
        ]
      }
    )
  }

  if (record) {
    const supervisor = [record.requestSupervisor, record.requestSupervisorPosition].filter(Boolean).join(', ')
    const remaining = Math.max(0, Math.round((record.requiredHours - record.hoursRendered) * 100) / 100)

    panels.push(
      {
        id: 'ojt',
        kind: 'info',
        title: 'OJT Assignment',
        icon: 'fas fa-building',
        description: 'Set by HR when you were hired. Contact HR if anything here is wrong.',
        groups: [
          {
            heading: 'Placement',
            items: [
              { label: 'Department', value: record.department },
              { label: 'Office', value: record.office },
              { label: 'Supervisor', value: supervisor },
              { label: 'Applicant No.', value: record.applicantNo },
              { label: 'Status', value: record.status }
            ]
          },
          {
            heading: 'Schedule',
            items: [
              { label: 'Hire Date', value: formatDate(record.hireDate) },
              { label: 'Start – End', value: record.startDate ? `${formatDate(record.startDate)} – ${formatDate(record.endDate)}` : '' },
              { label: 'Duration', value: record.durationDays ? `${record.durationDays} day(s)${record.excludeFriday ? ', Fridays excluded' : ''}` : '' }
            ]
          },
          {
            heading: 'Hours',
            items: [
              { label: 'Required', value: record.requiredHours },
              { label: 'Rendered', value: record.hoursRendered },
              { label: 'Remaining', value: remaining }
            ]
          },
          {
            heading: 'Application',
            items: [
              { label: 'Date Applied', value: formatDate(record.applicationDate) },
              { label: 'Date Accepted', value: formatDate(record.actionDate) },
              { label: 'HR Remarks', value: record.remarks }
            ]
          }
        ]
      },
      {
        id: 'orientation',
        kind: 'info',
        title: 'Orientation',
        icon: 'fas fa-chalkboard-teacher',
        description: 'Your orientation schedule, set by HR.',
        groups: [
          {
            items: [
              { label: 'Date', value: formatDate(record.orientationDate) },
              { label: 'Time', value: record.orientationTime },
              { label: 'Venue / Office', value: record.orientationOffice },
              { label: 'Confirmed', value: yesNo(record.orientationConfirmed) }
            ]
          }
        ]
      },
      {
        id: 'requirements',
        kind: 'requirements',
        title: 'Requirements',
        icon: 'fas fa-clipboard-check',
        description: 'Documents you submitted with your application.'
      }
    )
  }

  const signatory = signatoryRecord.value
  if (signatory) {
    panels.push({
      id: 'signatory',
      kind: 'info',
      title: 'Signatory Record',
      icon: 'fas fa-signature',
      description: 'Your entry in the Signatories directory. HR approval of an office or position change updates it.',
      groups: [
        {
          items: [
            { label: 'Name on Documents', value: signatory.name },
            { label: 'Position', value: signatory.position },
            { label: 'Department', value: signatory.department },
            { label: 'Email', value: signatory.email },
            { label: 'Approves', value: signatory.approvalScope === 'Both' ? 'Certificates and DTRs' : signatory.approvalScope === 'DTR' ? 'DTRs' : 'Certificates' }
          ]
        }
      ]
    })
  }

  panels.push({
    id: 'account',
    kind: 'info',
    title: 'Account',
    icon: 'fas fa-id-badge',
    description: 'Roles are managed by an HR Admin. Change your password under Security.',
    groups: [
      {
        items: [
          { label: 'Role', value: roleLabel.value, badges: profileRoles.value.map((role) => ({ text: role, class: roleBadgeClass(role) })) },
          { label: 'Email', value: 'status', badges: [statusBadge(accountStatus.emailConfirmed, 'Verified', 'Not verified', 'text-bg-danger')] },
          { label: 'HR Approval', value: 'status', badges: [statusBadge(accountStatus.isApproved, 'Approved', 'Pending')] },
          { label: 'Member Since', value: formatDate(profileCreatedAt.value) }
        ]
      }
    ]
  })

  return panels
})

const activePanelId = ref('personal')
const activePanel = computed(() =>
  profilePanels.value.find((panel) => panel.id === activePanelId.value) || profilePanels.value[0]
)

/* Marks a section in the list when one of its fields is waiting for HR. */
function panelHasPending(panel) {
  return panel.kind === 'form' && panel.fields.some((item) => pendingValue(item.key) !== null)
}

function isEditable(key) {
  return editableFields.value.includes(key)
}

function needsApproval(key) {
  return approvalFields.value.includes(key)
}

/* The value a pending request asks for, or null when the field is not in it. */
function pendingValue(key) {
  const change = pendingRequest.value?.changes?.find((item) => item.field === key)
  return change ? change.newValue ?? '' : null
}

function fieldInvalid(item) {
  if (!profileSubmitted.value || !isEditable(item.key)) return false
  const value = profileForm[item.key]
  if (item.type === 'email') return !isValidEmail(value)
  return Boolean(item.required) && !value
}

const initials = computed(() => {
  const first = (savedValues.value.firstName || '').trim().charAt(0)
  const last = (savedValues.value.lastName || '').trim().charAt(0)
  return `${first}${last}`.toUpperCase() || '?'
})

function applyProfile(profile) {
  const values = profile.values || {}
  for (const key of PROFILE_FIELD_KEYS) profileForm[key] = values[key] || ''
  profileForm.avatarUrl = profile.avatarUrl || ''
  savedAvatarUrl.value = profile.avatarUrl || ''

  savedValues.value = { ...values }
  editableFields.value = profile.editableFields || []
  approvalFields.value = profile.approvalFields || []
  internRecord.value = profile.intern || null
  signatoryRecord.value = profile.signatory || null
  accountStatus.emailConfirmed = profile.emailConfirmed !== false
  accountStatus.isApproved = profile.isApproved !== false
  serverOutdated.value = !profile.values || (profile.version || 0) < PROFILE_VERSION
  schoolOptions.value = profile.schoolOptions || []
  pendingRequest.value = profile.pendingRequest || null
  latestReview.value = profile.latestReview || null
  profileRoles.value = profile.roles || []
  profileCreatedAt.value = profile.createdAt || ''

  // Keep the navbar greeting and the stored session in sync.
  persistProfile({
    id: profile.id,
    email: profile.email,
    firstName: profile.firstName,
    lastName: profile.lastName,
    fullName: profile.fullName,
    office: profile.office,
    position: profile.position,
    avatarUrl: profile.avatarUrl,
    roles: profile.roles,
    createdAt: profile.createdAt
  })
  window.dispatchEvent(new Event('ojt:profile-changed'))
}

/* Sidebar sub-items link to account.html#security, #users and #changes.
   Follow the hash so clicking them switches the view without a page reload. */
function readTabFromUrl() {
  activeTab.value = tabFromHash()

  if (activeTab.value === 'users' && !usersLoaded.value && !isLoadingUsers.value) {
    loadUsers()
  }

  if (activeTab.value === 'changes' && !isLoadingChanges.value) {
    loadChanges()
  }
}

async function loadProfile() {
  isLoadingProfile.value = true
  profileError.value = ''

  try {
    const profile = await accountAPI.getProfile()
    applyProfile(profile)
  } catch (error) {
    profileError.value = getApiErrorMessage(error, 'Failed to load your profile.')
  } finally {
    isLoadingProfile.value = false
  }
}

function validateProfileForm() {
  for (const panel of profilePanels.value) {
    if (panel.kind !== 'form') continue
    for (const item of panel.fields) {
      if (!isEditable(item.key)) continue
      const value = profileForm[item.key]
      const problem = item.type === 'email' && !isValidEmail(value)
        ? 'Please enter a valid email address.'
        : item.required && !value ? `${item.label} is required.` : ''
      if (problem) {
        // Show the section the problem is in.
        activePanelId.value = panel.id
        return problem
      }
    }
  }
  return ''
}

async function saveProfile() {
  profileSubmitted.value = true
  profileFormError.value = ''

  const problem = validateProfileForm()
  if (problem) {
    profileFormError.value = problem
    return
  }

  isSavingProfile.value = true

  // Only the fields this user may change; the API ignores the rest.
  const payload = { avatarUrl: profileForm.avatarUrl || null }
  for (const key of editableFields.value) payload[key] = (profileForm[key] || '').trim()

  try {
    const updated = await accountAPI.updateProfile(payload)

    applyProfile(updated)
    profileSubmitted.value = false
    const sentForApproval = /HR for approval/.test(updated.message || '')
    showToast(updated.message || 'Profile updated successfully.', sentForApproval ? 'warning' : 'success')
  } catch (error) {
    profileFormError.value = getApiErrorMessage(error, 'Failed to update your profile.')
  } finally {
    isSavingProfile.value = false
  }
}

async function cancelChangeRequest() {
  if (!pendingRequest.value || isCancellingRequest.value) return
  if (!window.confirm('Withdraw your change request? Nothing in it will be changed.')) return

  isCancellingRequest.value = true
  try {
    const updated = await accountAPI.cancelChangeRequest()
    applyProfile(updated)
    showToast(updated.message || 'Your change request was withdrawn.')
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not withdraw the request.'), 'danger')
  } finally {
    isCancellingRequest.value = false
  }
}

/**
 * Reads the selected image, centre-crops it to a square and compresses it to
 * a 256x256 JPEG data URL. Keeping the image small avoids oversized API
 * payloads while still looking sharp in the profile card.
 */
function resizeImage(file, size) {
  return new Promise((resolve, reject) => {
    const reader = new FileReader()

    reader.onload = () => {
      const image = new Image()

      image.onload = () => {
        const canvas = document.createElement('canvas')
        canvas.width = size
        canvas.height = size

        const context = canvas.getContext('2d')
        if (!context) {
          reject(new Error('Could not process that image.'))
          return
        }

        const scale = Math.max(size / image.width, size / image.height)
        const width = image.width * scale
        const height = image.height * scale

        context.drawImage(
          image,
          (size - width) / 2,
          (size - height) / 2,
          width,
          height
        )

        resolve(canvas.toDataURL('image/jpeg', 0.86))
      }

      image.onerror = () => reject(new Error('Could not read that image.'))
      image.src = reader.result
    }

    reader.onerror = () => reject(new Error('Could not read the selected file.'))
    reader.readAsDataURL(file)
  })
}

/* Profile picture limits, shared with the API (src/utils/uploads.js). */
const avatarRule = ref(DEFAULT_UPLOAD_POLICY.avatar)
const avatarAccept = computed(() => acceptAttribute(avatarRule.value))
const avatarHint = computed(() => describeUploadRule(avatarRule.value))

async function handleAvatarChange(event) {
  const input = event.target
  const files = Array.from(input.files || [])
  input.value = ''

  if (files.length === 0) return

  const problem = await validateUploadFiles(files, avatarRule.value)
  if (problem) {
    showToast(problem, 'danger')
    return
  }

  const file = files[0]
  try {
    profileForm.avatarUrl = await resizeImage(file, 256)
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not read that image.'), 'danger')
  }
}

/* ============================================================
   SECURITY
   ============================================================ */
const passwordForm = reactive({
  currentPassword: '',
  newPassword: '',
  confirmPassword: ''
})
const passwordSubmitted = ref(false)
const passwordError = ref('')
const passwordSuccess = ref('')
const isSavingPassword = ref(false)
const showPasswords = ref(false)

const newPasswordInvalid = computed(() => {
  if (!passwordSubmitted.value) return false
  const value = passwordForm.newPassword
  return !value || value.length < 8 || !/\d/.test(value)
})

const confirmPasswordInvalid = computed(() => {
  if (!passwordSubmitted.value) return false
  return passwordForm.confirmPassword !== passwordForm.newPassword
})

async function submitPasswordChange() {
  passwordSubmitted.value = true
  passwordError.value = ''
  passwordSuccess.value = ''

  const current = passwordForm.currentPassword
  const next = passwordForm.newPassword
  const confirm = passwordForm.confirmPassword

  if (!current) {
    passwordError.value = 'Current password is required.'
    return
  }

  if (!next || next.length < 8) {
    passwordError.value = 'New password must be at least 8 characters long.'
    return
  }

  if (!/\d/.test(next)) {
    passwordError.value = 'New password must include at least one number.'
    return
  }

  if (next !== confirm) {
    passwordError.value = 'New password and confirmation do not match.'
    return
  }

  if (next === current) {
    passwordError.value = 'New password must be different from the current password.'
    return
  }

  isSavingPassword.value = true

  try {
    await accountAPI.changePassword({
      currentPassword: current,
      newPassword: next,
      confirmPassword: confirm
    })

    passwordSuccess.value = 'Password changed successfully.'
    passwordForm.currentPassword = ''
    passwordForm.newPassword = ''
    passwordForm.confirmPassword = ''
    passwordSubmitted.value = false
    showToast('Password changed successfully.')
  } catch (error) {
    passwordError.value = getApiErrorMessage(error, 'Failed to change your password.')
  } finally {
    isSavingPassword.value = false
  }
}

/* ============================================================
   USER MANAGEMENT (ADMIN)
   ============================================================ */
/* Search, role filter and paging all happen on the server. */
const usersError = ref('')
const userRoleFilter = ref('all')

const {
  items: users,
  total: usersTotal,
  page: usersPage,
  pageSize: usersPageSize,
  totalPages: usersTotalPages,
  search: userSearch,
  loading: isLoadingUsers,
  loaded: usersLoaded,
  load: fetchUsers,
  goTo: goToUsersPage,
  reset: resetUsers
} = usePagedList(
  (params) => adminUsersAPI.getPage({ ...params, role: userRoleFilter.value === 'all' ? undefined : userRoleFilter.value }),
  { onError: (error) => { usersError.value = getApiErrorMessage(error, 'Failed to load users.') } }
)

watch(userRoleFilter, () => { usersError.value = ''; resetUsers() })

function loadUsers() {
  usersError.value = ''
  return fetchUsers()
}

/* ---- Add / edit modal ---- */
const userModalEl = ref(null)
let userModal = null
const isSavingUser = ref(false)
const resettingUserId = ref('')
const approvingUserId = ref('')

/* HR side of the two-step verification for self-registered accounts. */
async function approveUser(user) {
  if (!user?.id || approvingUserId.value) return
  const message = `Approve the account of ${user.fullName || user.email}? They can sign in once their email is verified.`
  if (!window.confirm(message)) return

  approvingUserId.value = user.id
  try {
    const updated = await adminUsersAPI.approve(user.id)
    users.value = users.value.map((item) => (item.id === user.id ? { ...item, ...updated } : item))
    showToast(
      user.emailConfirmed
        ? `${user.email} was approved and can now sign in.`
        : `${user.email} was approved. They can sign in after verifying their email.`
    )
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not approve this account.'), 'danger')
  } finally {
    approvingUserId.value = ''
  }
}
/* ---- Lock / unlock ---- */
const lockModalEl = ref(null)
let lockModal = null
const lockingUserId = ref('')
const lockTarget = ref(null)
const lockReason = ref('')
const lockSubmitted = ref(false)
const lockFormError = ref('')
const signedInUserId = currentUser()?.id || ''

function isCurrentUser(user) {
  return Boolean(user?.id) && user.id === signedInUserId
}

function lockTitle(user) {
  const by = user.lockedByName ? ` by ${user.lockedByName}` : ''
  const when = user.lockedAt ? ` on ${formatDate(user.lockedAt)}` : ''
  return `Locked${by}${when}. Sign-in is refused until an HR admin unlocks it.`
}

function replaceUser(updated) {
  users.value = users.value.map((item) => (item.id === updated.id ? { ...item, ...updated } : item))
}

function openLockUser(user) {
  if (!user?.id || isCurrentUser(user)) return
  lockTarget.value = user
  lockReason.value = ''
  lockSubmitted.value = false
  lockFormError.value = ''
  lockModal.show()
}

function closeLockModal() {
  if (lockingUserId.value) return
  lockModal.hide()
  removeModalBackdrops()
}

async function confirmLockUser() {
  lockSubmitted.value = true
  lockFormError.value = ''
  const user = lockTarget.value
  const reason = lockReason.value.trim()
  if (!user || reason.length < 3 || lockingUserId.value) return

  lockingUserId.value = user.id
  try {
    replaceUser(await adminUsersAPI.lock(user.id, reason))
    lockingUserId.value = ''
    closeLockModal()
    showToast(`${user.email} is locked. Their open sessions end on the next action.`, 'warning')
  } catch (error) {
    lockFormError.value = getApiErrorMessage(error, 'Could not lock this account.')
  } finally {
    lockingUserId.value = ''
  }
}

async function unlockUser(user) {
  if (!user?.id || lockingUserId.value) return
  const message = `Unlock the account of ${user.fullName || user.email}? They can sign in again with their current password.`
  if (!window.confirm(message)) return

  lockingUserId.value = user.id
  try {
    replaceUser(await adminUsersAPI.unlock(user.id))
    showToast(`${user.email} is unlocked and can sign in again.`)
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not unlock this account.'), 'danger')
  } finally {
    lockingUserId.value = ''
  }
}

const userSubmitted = ref(false)
const userFormError = ref('')
const availablePeople = ref([])
const selectedPerson = ref('')

const userForm = reactive({
  id: '',
  firstName: '',
  lastName: '',
  email: '',
  office: '',
  position: '',
  role: 'Intern'
})

const isEditingUser = computed(() => Boolean(userForm.id))

function resetUserForm() {
  userForm.id = ''
  userForm.firstName = ''
  userForm.lastName = ''
  userForm.email = ''
  userForm.office = ''
  userForm.position = ''
  userForm.role = 'Intern'
  userSubmitted.value = false
  userFormError.value = ''
}

function openCreateUser() {
  resetUserForm()
  selectedPerson.value = ''
  loadAvailablePeople()
  userModal.show()
}

async function loadAvailablePeople() {
  try {
    availablePeople.value = await adminUsersAPI.availablePeople()
  } catch {
    availablePeople.value = []
  }
}

function applySelectedPerson() {
  const person = availablePeople.value.find(
    (item) => `${item.source}-${item.id}` === selectedPerson.value
  )
  if (!person) return

  const name = (person.fullName || '').trim()
  if (name.includes(',')) {
    const [last, ...rest] = name.split(',')
    userForm.lastName = last.trim()
    userForm.firstName = rest.join(',').trim()
  } else {
    const parts = name.split(/\s+/)
    userForm.firstName = parts.length > 1 ? parts.slice(0, -1).join(' ') : name
    userForm.lastName = parts.length > 1 ? parts[parts.length - 1] : ''
  }

  userForm.email = person.email || ''
  userForm.office = person.office || ''
  userForm.position = person.position || ''
  userForm.role = person.role || 'Intern'
}

async function sendPasswordReset(user) {
  if (!user?.id || resettingUserId.value) return
  resettingUserId.value = user.id
  try {
    const result = await adminUsersAPI.sendPasswordReset(user.id)
    showToast(result?.message || `A password reset link was emailed to ${user.email}.`)
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not email the password reset link.'), 'danger')
  } finally {
    resettingUserId.value = ''
  }
}

function openEditUser(user) {
  resetUserForm()
  selectedPerson.value = ''
  userForm.id = user.id
  userForm.firstName = user.firstName || ''
  userForm.lastName = user.lastName || ''
  userForm.email = user.email || ''
  userForm.office = user.office || ''
  userForm.position = user.position || ''
  userForm.role = user.roles?.[0] || 'Intern'
  userModal.show()
}

function closeUserModal() {
  if (isSavingUser.value) return
  userModal.hide()
  removeModalBackdrops()
}

function validateUserForm() {
  if (!userForm.firstName || !userForm.lastName) {
    return 'First name and last name are required.'
  }

  if (!isValidEmail(userForm.email)) {
    return 'Please enter a valid email address.'
  }

  if (!userForm.office) {
    return 'Please select an office.'
  }

  if (!roleOptions.includes(userForm.role)) {
    return 'Please choose a valid role.'
  }

  if (userForm.role !== 'Intern' && !userForm.position) {
    return 'Please enter the position of this Supervisor or HR Admin.'
  }

  return ''
}

async function saveUser() {
  userSubmitted.value = true
  userFormError.value = ''

  const validationError = validateUserForm()
  if (validationError) {
    userFormError.value = validationError
    return
  }

  isSavingUser.value = true

  const payload = {
    firstName: userForm.firstName.trim(),
    lastName: userForm.lastName.trim(),
    email: userForm.email.trim(),
    office: userForm.office.trim() || null,
    position: userForm.role === 'Intern' ? '' : userForm.position.trim(),
    role: userForm.role
  }

  try {
    if (isEditingUser.value) {
      const updated = await adminUsersAPI.update(userForm.id, payload)
      replaceUser(updated)
      // A new name or role can move the user to another page or out of the
      // current filter, so reload the page from the server.
      loadUsers()

      // If the admin edited their own account, update the stored session too.
      if (updated.id === currentUser()?.id) {
        persistProfile({ ...currentUser(), ...updated })
        window.dispatchEvent(new Event('ojt:profile-changed'))
      }

      showToast('User updated successfully.')
    } else {
      await adminUsersAPI.create(payload)
      loadUsers()
      showToast(`User created. A temporary password was emailed to ${payload.email}.`)
    }

    userSubmitted.value = false
    userModal.hide()
    removeModalBackdrops()
  } catch (error) {
    userFormError.value = getApiErrorMessage(error, 'Failed to save the user.')
  } finally {
    isSavingUser.value = false
  }
}

/* ============================================================
   PROFILE CHANGE REQUESTS (ADMIN)
   ============================================================ */
const changesError = ref('')
const changeStatusFilter = ref('Pending')

const {
  items: changeRequests,
  total: changesTotal,
  page: changesPage,
  pageSize: changesPageSize,
  totalPages: changesTotalPages,
  search: changeSearch,
  loading: isLoadingChanges,
  loaded: changesLoaded,
  load: fetchChanges,
  goTo: goToChangesPage,
  reset: resetChanges
} = usePagedList(
  (params) => profileChangesAPI.getPage({ ...params, status: changeStatusFilter.value }),
  { onError: (error) => { changesError.value = getApiErrorMessage(error, 'Failed to load change requests.') } }
)

watch(changeStatusFilter, () => { changesError.value = ''; resetChanges() })

function loadChanges() {
  changesError.value = ''
  return fetchChanges()
}

function changeStatusClass(status) {
  if (status === 'Pending') return 'text-bg-warning'
  if (status === 'Approved') return 'text-bg-success'
  if (status === 'Rejected') return 'text-bg-danger'
  return 'text-bg-secondary'
}

const reviewingChangeId = ref(0)
const rejectModalEl = ref(null)
let rejectModal = null
const rejectTarget = ref(null)
const rejectReason = ref('')
const rejectSubmitted = ref(false)
const rejectFormError = ref('')

async function approveChange(request) {
  if (!request?.id || reviewingChangeId.value) return
  const list = request.changes.map((c) => `• ${c.label}: ${c.oldValue || '(blank)'} → ${c.newValue || '(blank)'}`).join('\n')
  if (!window.confirm(`Approve these changes for ${request.userName}?\n\n${list}`)) return

  reviewingChangeId.value = request.id
  try {
    await profileChangesAPI.approve(request.id)
    showToast(`The changes for ${request.userName} were approved and applied.`)
    loadChanges()
  } catch (error) {
    showToast(getApiErrorMessage(error, 'Could not approve this request.'), 'danger')
  } finally {
    reviewingChangeId.value = 0
  }
}

function openRejectChange(request) {
  rejectTarget.value = request
  rejectReason.value = ''
  rejectSubmitted.value = false
  rejectFormError.value = ''
  rejectModal.show()
}

function closeRejectModal() {
  if (reviewingChangeId.value) return
  rejectModal.hide()
  removeModalBackdrops()
}

async function confirmRejectChange() {
  rejectSubmitted.value = true
  rejectFormError.value = ''
  const request = rejectTarget.value
  const reason = rejectReason.value.trim()
  if (!request || reason.length < 3 || reviewingChangeId.value) return

  reviewingChangeId.value = request.id
  try {
    await profileChangesAPI.reject(request.id, reason)
    reviewingChangeId.value = 0
    closeRejectModal()
    showToast(`The changes for ${request.userName} were rejected.`, 'warning')
    loadChanges()
  } catch (error) {
    rejectFormError.value = getApiErrorMessage(error, 'Could not reject this request.')
  } finally {
    reviewingChangeId.value = 0
  }
}

/* ============================================================
   LIFECYCLE
   ============================================================ */
onMounted(() => {
  userModal = new Modal(userModalEl.value)
  lockModal = new Modal(lockModalEl.value)
  rejectModal = new Modal(rejectModalEl.value)
  loadUploadPolicy().then((policy) => {
    avatarRule.value = policy.avatar || DEFAULT_UPLOAD_POLICY.avatar
  })
  toast = new Toast(document.getElementById('accountToast'), { autohide: false })
  toastEl.value = document.getElementById('accountToast')

  readTabFromUrl()
  window.addEventListener('hashchange', readTabFromUrl)
  loadProfile()
})

onBeforeUnmount(() => {
  userModal?.dispose()
  lockModal?.dispose()
  rejectModal?.dispose()
  toast?.dispose()
  window.removeEventListener('hashchange', readTabFromUrl)
  window.clearTimeout(notificationTimeout.value)
})
</script>

<style scoped>
/* ================= Profile: list of sections + one section at a time ================= */
.account-layout {
  display: grid;
  grid-template-columns: 250px minmax(0, 1fr);
  gap: 1.25rem;
  align-items: start;
}

.account-side,
.account-content {
  border: 1px solid rgba(0, 0, 0, 0.08);
  border-radius: 12px;
  background: #ffffff;
  box-shadow: 0 1px 6px rgba(15, 23, 42, 0.04);
}

.account-side {
  position: sticky;
  top: 1rem;
  overflow: hidden;
}

/* Photo and name */
.account-identity {
  padding: 1.5rem 1rem 1.1rem;
  border-bottom: 1px solid rgba(0, 0, 0, 0.06);
  text-align: center;
}

.account-avatar {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 84px;
  height: 84px;
  margin: 0 auto 0.75rem;
  overflow: hidden;
  border-radius: 50%;
  background: linear-gradient(135deg, #ff8c1a, #cc6a0f);
  color: #ffffff;
  font-size: 1.75rem;
  font-weight: 800;
  letter-spacing: 0.05em;
}

.account-avatar img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}

.account-identity-name {
  color: #212529;
  font-weight: 700;
  line-height: 1.3;
  overflow-wrap: anywhere;
}

.account-identity-meta {
  color: #6c757d;
  font-size: 0.82rem;
  overflow-wrap: anywhere;
}

.account-photo-actions {
  display: flex;
  justify-content: center;
  align-items: center;
  gap: 0.4rem;
  margin-top: 0.6rem;
  font-size: 0.82rem;
}

.account-photo-actions .btn-link {
  font-size: 0.82rem;
  text-decoration: none;
}

/* Section list */
.account-nav {
  display: flex;
  flex-direction: column;
  padding: 0.5rem;
}

.account-nav-item {
  display: flex;
  align-items: center;
  gap: 0.65rem;
  width: 100%;
  padding: 0.55rem 0.75rem;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: #495057;
  font-size: 0.9rem;
  text-align: left;
}

.account-nav-item:hover {
  background: #f8f9fa;
  color: #212529;
}

.account-nav-item.active {
  background: #fff0dc;
  color: #a85300;
  font-weight: 600;
}

.account-nav-icon {
  width: 1.1rem;
  text-align: center;
  opacity: 0.8;
}

.account-nav-dot {
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: #f0ad4e;
}

/* Selected section */
.account-content {
  padding: 1.5rem 1.75rem;
}

.account-content-header {
  margin-bottom: 1.25rem;
}

.account-content-title {
  margin: 0;
  color: #212529;
  font-size: 1.15rem;
  font-weight: 700;
}

.account-content-description {
  margin: 0.2rem 0 0;
  color: #6c757d;
  font-size: 0.85rem;
}

.account-field-label {
  margin-bottom: 0.3rem;
  color: #495057;
  font-size: 0.85rem;
  font-weight: 600;
}

.approval-icon {
  color: #cc6a0f;
  font-size: 0.75rem;
}

.account-content-footer {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 0.75rem;
  margin-top: 1.5rem;
  padding-top: 1rem;
  border-top: 1px solid rgba(0, 0, 0, 0.06);
}

/* Read-only details: label on the left, value on the right */
.info-group + .info-group {
  margin-top: 1.25rem;
}

.info-group-heading {
  margin: 0 0 0.25rem;
  color: #a85300;
  font-size: 0.72rem;
  font-weight: 700;
  letter-spacing: 0.06em;
  text-transform: uppercase;
}

.info-list {
  margin: 0;
  padding: 0;
  list-style: none;
}

.info-row {
  display: grid;
  grid-template-columns: minmax(130px, 32%) 1fr;
  gap: 1rem;
  padding: 0.55rem 0;
  border-bottom: 1px solid rgba(0, 0, 0, 0.05);
}

.info-row:last-child {
  border-bottom: 0;
}

.info-row dt {
  color: #6c757d;
  font-size: 0.85rem;
  font-weight: 500;
}

.info-row dd {
  margin: 0;
  color: #212529;
  font-size: 0.9rem;
  white-space: pre-line;
  overflow-wrap: anywhere;
}

.requirement-row {
  grid-template-columns: 1fr auto;
  font-size: 0.88rem;
}

@media (max-width: 991.98px) {
  .account-layout {
    grid-template-columns: 1fr;
  }

  .account-side {
    position: static;
  }

  /* The section list becomes a row of scrollable pills. */
  .account-nav {
    flex-direction: row;
    gap: 0.25rem;
    overflow-x: auto;
  }

  .account-nav-item {
    flex: 0 0 auto;
    width: auto;
    white-space: nowrap;
  }

  .account-content {
    padding: 1.25rem;
  }
}

@media (max-width: 575.98px) {
  .info-row {
    grid-template-columns: 1fr;
    gap: 0.1rem;
  }
}

/* ================= User Management and Profile Change Requests ================= */
.change-list li + li {
  margin-top: 0.2rem;
}

.user-lock-reason {
  max-width: 260px;
  white-space: normal;
}

.user-avatar {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 34px;
  height: 34px;
  overflow: hidden;
  flex: 0 0 auto;
  border-radius: 50%;
  background: #fff0dc;
  color: #a85300;
  font-size: 0.72rem;
  font-weight: 800;
}

.user-avatar img {
  width: 100%;
  height: 100%;
  object-fit: cover;
}
</style>
