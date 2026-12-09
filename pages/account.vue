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

      <div v-else class="row g-3">
        <div class="col-lg-4">
          <div class="card shadow-sm h-100">
            <div class="card-body text-center d-flex flex-column align-items-center justify-content-center">
              <div class="account-avatar mb-3">
                <img v-if="profileForm.avatarUrl" :src="apiAssetUrl(profileForm.avatarUrl)" alt="Profile picture" />
                <span v-else>{{ initials }}</span>
              </div>

              <h4 class="mb-1 text-dark">{{ profileForm.firstName }} {{ profileForm.lastName }}</h4>
              <p class="text-muted mb-2">{{ profileForm.email }}</p>

              <div class="d-flex flex-wrap gap-1 justify-content-center mb-3">
                <span
                  v-for="role in profileRoles"
                  :key="role"
                  class="badge"
                  :class="roleBadgeClass(role)"
                >
                  {{ role }}
                </span>
              </div>

              <div class="d-flex flex-wrap gap-2 justify-content-center">
                <label class="btn btn-primary btn-sm mb-0" :class="{ disabled: isSavingProfile }">
                  <i class="fas fa-camera me-1"></i>
                  {{ profileForm.avatarUrl ? 'Change Photo' : 'Upload Photo' }}
                  <input
                    ref="avatarInput"
                    type="file"
                    :accept="avatarAccept"
                    class="d-none"
                    :disabled="isSavingProfile"
                    @change="handleAvatarChange"
                  />
                </label>
                <button
                  v-if="profileForm.avatarUrl"
                  type="button"
                  class="btn btn-outline-secondary btn-sm"
                  :disabled="isSavingProfile"
                  @click="profileForm.avatarUrl = ''"
                >
                  Remove
                </button>
              </div>

              <p class="text-muted small mt-3 mb-0">
                {{ avatarHint }}. The photo is resized to 256&times;256.
              </p>
            </div>
          </div>
        </div>

        <div class="col-lg-8">
          <div class="card shadow-sm h-100">
            <div class="card-header">
              <h3 class="card-title mb-0">Profile Information</h3>
            </div>
            <div class="card-body">
              <div v-if="profileFormError" class="alert alert-danger py-2">
                {{ profileFormError }}
              </div>

              <form novalidate @submit.prevent="saveProfile">
                <div class="row g-3">
                  <div class="col-md-6">
                    <label for="accountFirstName" class="form-label fw-semibold">First Name</label>
                    <input
                      id="accountFirstName"
                      v-model.trim="profileForm.firstName"
                      type="text"
                      class="form-control"
                      :class="{ 'is-invalid': profileSubmitted && !profileForm.firstName }"
                      maxlength="50"
                      autocomplete="given-name"
                      :disabled="isSavingProfile"
                    />
                    <div class="invalid-feedback">First name is required.</div>
                  </div>

                  <div class="col-md-6">
                    <label for="accountLastName" class="form-label fw-semibold">Last Name</label>
                    <input
                      id="accountLastName"
                      v-model.trim="profileForm.lastName"
                      type="text"
                      class="form-control"
                      :class="{ 'is-invalid': profileSubmitted && !profileForm.lastName }"
                      maxlength="50"
                      autocomplete="family-name"
                      :disabled="isSavingProfile"
                    />
                    <div class="invalid-feedback">Last name is required.</div>
                  </div>

                  <div class="col-md-6">
                    <label for="accountEmail" class="form-label fw-semibold">Email</label>
                    <input
                      id="accountEmail"
                      v-model.trim="profileForm.email"
                      type="email"
                      class="form-control"
                      :class="{ 'is-invalid': profileSubmitted && !isValidEmail(profileForm.email) }"
                      maxlength="256"
                      autocomplete="email"
                      :disabled="isSavingProfile"
                    />
                    <div class="invalid-feedback">Enter a valid email address.</div>
                  </div>

                  <div class="col-md-6">
                    <label for="accountOffice" class="form-label fw-semibold">Office</label>
                    <select
                      id="accountOffice"
                      v-model.trim="profileForm.office"
                      class="form-select"
                      :class="{ 'is-invalid': profileSubmitted && !profileForm.office }"
                      required
                      :disabled="isSavingProfile"
                    >
                      <option value="" disabled>-- Select Office --</option>
                      <option v-if="profileForm.office && !officeOptions.includes(profileForm.office)" :value="profileForm.office">
                        {{ profileForm.office }}
                      </option>
                      <option v-for="office in officeOptions" :key="office" :value="office">
                        {{ office }}
                      </option>
                    </select>
                    <div class="invalid-feedback">Please select an office.</div>
                  </div>

                  <div class="col-md-6">
                    <label class="form-label fw-semibold d-block">Role</label>
                    <div class="d-flex flex-wrap gap-1 pt-1">
                      <span
                        v-for="role in profileRoles"
                        :key="role"
                        class="badge"
                        :class="roleBadgeClass(role)"
                      >
                        {{ role }}
                      </span>
                      <span v-if="profileRoles.length === 0" class="text-muted small">No role assigned</span>
                    </div>
                    <div class="form-text">Roles are managed by an HR Admin.</div>
                  </div>

                  <div class="col-md-6">
                    <label class="form-label fw-semibold d-block">Member Since</label>
                    <p class="form-control-plaintext mb-0 pt-1">{{ formatDate(profileCreatedAt) }}</p>
                  </div>
                </div>

                <div class="d-flex justify-content-end mt-4">
                  <button type="submit" class="btn btn-primary" :disabled="isSavingProfile">
                    <span
                      v-if="isSavingProfile"
                      class="spinner-border spinner-border-sm me-1"
                      aria-hidden="true"
                    ></span>
                    Save Changes
                  </button>
                </div>
              </form>
            </div>
          </div>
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
                  <th scope="col">Office</th>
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
                  <td class="text-dark">{{ user.office || '-' }}</td>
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

/* ============================================================
   PROFILE
   ============================================================ */
const isLoadingProfile = ref(false)
const profileError = ref('')
const isSavingProfile = ref(false)
const profileFormError = ref('')
const profileSubmitted = ref(false)
const profileRoles = ref([])
const profileCreatedAt = ref('')
const avatarInput = ref(null)

const profileForm = reactive({
  firstName: '',
  lastName: '',
  email: '',
  office: '',
  avatarUrl: ''
})

const initials = computed(() => {
  const first = (profileForm.firstName || '').trim().charAt(0)
  const last = (profileForm.lastName || '').trim().charAt(0)
  return `${first}${last}`.toUpperCase() || '?'
})

function applyProfile(profile) {
  profileForm.firstName = profile.firstName || ''
  profileForm.lastName = profile.lastName || ''
  profileForm.email = profile.email || ''
  profileForm.office = profile.office || ''
  profileForm.avatarUrl = profile.avatarUrl || ''
  profileRoles.value = profile.roles || []
  profileCreatedAt.value = profile.createdAt || ''

  // Keep the navbar greeting and the stored session in sync.
  persistProfile(profile)
  window.dispatchEvent(new Event('ojt:profile-changed'))
}

/* Sidebar sub-items link to account.html#security and account.html#users.
   Follow the hash so clicking them switches the view without a page reload. */
function readTabFromUrl() {
  activeTab.value = tabFromHash()

  if (activeTab.value === 'users' && !usersLoaded.value && !isLoadingUsers.value) {
    loadUsers()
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

async function saveProfile() {
  profileSubmitted.value = true
  profileFormError.value = ''

  if (!profileForm.firstName || !profileForm.lastName) {
    profileFormError.value = 'First name and last name are required.'
    return
  }

  if (!isValidEmail(profileForm.email)) {
    profileFormError.value = 'Please enter a valid email address.'
    return
  }

  if (!profileForm.office) {
    profileFormError.value = 'Please select an office.'
    return
  }

  isSavingProfile.value = true

  try {
    const updated = await accountAPI.updateProfile({
      firstName: profileForm.firstName.trim(),
      lastName: profileForm.lastName.trim(),
      email: profileForm.email.trim(),
      office: profileForm.office.trim() || null,
      avatarUrl: profileForm.avatarUrl || null
    })

    applyProfile(updated)
    profileSubmitted.value = false
    showToast('Profile updated successfully.')
  } catch (error) {
    profileFormError.value = getApiErrorMessage(error, 'Failed to update your profile.')
  } finally {
    isSavingProfile.value = false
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
  role: 'Intern'
})

const isEditingUser = computed(() => Boolean(userForm.id))

function resetUserForm() {
  userForm.id = ''
  userForm.firstName = ''
  userForm.lastName = ''
  userForm.email = ''
  userForm.office = ''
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
   LIFECYCLE
   ============================================================ */
onMounted(() => {
  userModal = new Modal(userModalEl.value)
  lockModal = new Modal(lockModalEl.value)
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
  toast?.dispose()
  window.removeEventListener('hashchange', readTabFromUrl)
  window.clearTimeout(notificationTimeout.value)
})
</script>

<style scoped>
.user-lock-reason {
  max-width: 260px;
  white-space: normal;
}

.account-avatar {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 128px;
  height: 128px;
  overflow: hidden;
  border-radius: 50%;
  background: linear-gradient(135deg, #ff8c1a, #cc6a0f);
  color: #ffffff;
  font-size: 2.5rem;
  font-weight: 800;
  letter-spacing: 0.05em;
  box-shadow: 0 10px 24px rgba(255, 140, 26, 0.28);
}

.account-avatar img {
  width: 100%;
  height: 100%;
  object-fit: cover;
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
